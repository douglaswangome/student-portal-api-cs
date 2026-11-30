using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using student_portal_api_cs.Models;
using student_portal_api_cs.Services.BusinessCentral;

namespace student_portal_api_cs.Controllers;

/// <summary>
/// A controller receives a request, asks BC for what it needs, and chooses a view (page) to
/// show. Each public method is an "action" and is reached through a URL:
///
///   GET  /Students                  -> Index   (list and search)
///   GET  /Students/Details?no=...   -> Details (one student)
///   GET  /Students/Create           -> Create  (empty form)
///   POST /Students/Create           -> Create  (form submitted)
///   GET  /Students/Edit?no=...      -> Edit    (form with current values)
///   POST /Students/Edit             -> Edit    (form submitted)
///   GET  /Students/FeeStatement     -> FeeStatement (PDF download)
/// </summary>
public sealed class StudentsController : Controller
{
    private static readonly int[] AllowedPageSizes = [10, 25, 50, 100];

    private readonly BcClient _bc;
    private readonly ILogger<StudentsController> _log;

    public StudentsController(BcClient bc, ILogger<StudentsController> log)
    {
        _bc = bc;
        _log = log;
    }

    // ---------------------------------------------------------------------------------
    // List + search
    // ---------------------------------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Index(string? q, int page = 1, int pageSize = 25, CancellationToken ct = default)
    {
        q = q?.Trim();
        if (page < 1) page = 1;
        if (!AllowedPageSizes.Contains(pageSize)) pageSize = 25;

        var model = new StudentListViewModel { Query = q, Page = page, PageSize = pageSize };

        // BC needs at least 2 characters to search.
        var searchText = q;
        if (!string.IsNullOrEmpty(q) && q.Length < 2)
        {
            model.Hint = "Type at least 2 characters to search.";
            searchText = null;
        }

        try
        {
            var result = await _bc.ListStudentsAsync(searchText, page, pageSize, ct);

            // An old link can point past the last page. Send it to page 1 instead of showing nothing.
            if (result.Items.Count == 0 && result.Total > 0 && page > 1)
                return RedirectToAction(nameof(Index), new { q, page = 1, pageSize });

            model.Items = result.Items;
            model.Total = result.Total;
        }
        catch (BcBusinessException ex)
        {
            model.ErrorMessage = ex.Message;
        }
        catch (BcUpstreamException ex)
        {
            _log.LogError(ex, "Could not list students (reference {Reference})", HttpContext.TraceIdentifier);
            model.ErrorMessage = FriendlyUpstreamMessage();
        }

        return View(model);
    }

    // ---------------------------------------------------------------------------------
    // One student
    // ---------------------------------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Details(string no, CancellationToken ct)
    {
        try
        {
            var student = await _bc.GetStudentAsync(no, ct);
            return View(new StudentDetailsViewModel
            {
                Student = student,
                JustRegistered = TempData["Registered"] as string == student.StudentNo,
            });
        }
        catch (BcBusinessException ex) when (ex.IsNotFound)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("StudentNotFound", no);
        }
        catch (BcUpstreamException ex)
        {
            _log.LogError(ex, "Could not load student {StudentNo} (reference {Reference})", no, HttpContext.TraceIdentifier);
            return View("Unavailable", FriendlyUpstreamMessage());
        }
    }

    // ---------------------------------------------------------------------------------
    // Register a new student
    // ---------------------------------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        await LoadLookupsAsync(null, ct);
        return View(new StudentFormModel());
    }

    // [ValidateAntiForgeryToken] rejects forms that did not come from our own page. This
    // blocks "cross-site request forgery": another website secretly posting to us.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StudentFormModel form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var created = await _bc.RegisterStudentAsync(form.ToCreatePayload(), ct);

                // "Post / Redirect / Get": after a successful POST we redirect to a normal page.
                // Otherwise pressing F5 would submit the form again and register a duplicate.
                TempData["Registered"] = created.StudentNo;
                return RedirectToAction(nameof(Details), new { no = created.StudentNo });
            }
            catch (BcBusinessException ex)
            {
                AddBusinessErrors(ex);
            }
            catch (BcUpstreamException ex)
            {
                _log.LogError(ex, "Could not register a student (reference {Reference})", HttpContext.TraceIdentifier);
                ModelState.AddModelError(string.Empty, FriendlyUpstreamMessage());
            }
        }

        await LoadLookupsAsync(form, ct);
        return View(form);
    }

    // ---------------------------------------------------------------------------------
    // Edit a student
    // ---------------------------------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Edit(string no, CancellationToken ct)
    {
        try
        {
            var student = await _bc.GetStudentAsync(no, ct);
            var form = StudentFormModel.FromStudent(student);
            await LoadLookupsAsync(form, ct);
            return View(form);
        }
        catch (BcBusinessException ex) when (ex.IsNotFound)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("StudentNotFound", no);
        }
        catch (BcUpstreamException ex)
        {
            _log.LogError(ex, "Could not load student {StudentNo} for editing (reference {Reference})", no, HttpContext.TraceIdentifier);
            return View("Unavailable", FriendlyUpstreamMessage());
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(StudentFormModel form, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(form.StudentNo) || string.IsNullOrWhiteSpace(form.Version))
            return BadRequest();

        try
        {
            // Compare the form with what BC holds now, to find out which fields were changed.
            var original = await _bc.GetStudentAsync(form.StudentNo, ct);
            var changes = form.ToChangedPayload(original);

            // Older records can have gaps (a missing last name, say). Ignore validation problems
            // in fields the person did not touch, so they are not blocked from fixing something else.
            var touched = changes.Keys.Select(ToPascalCase).ToHashSet();
            foreach (var key in ModelState.Where(e => e.Value?.Errors.Count > 0).Select(e => e.Key).ToList())
                if (key.Length > 0 && !touched.Contains(key))
                    ModelState.Remove(key);

            if (ModelState.IsValid)
            {
                if (changes.Count == 0)
                {
                    TempData["Info"] = "There were no changes to save.";
                    return RedirectToAction(nameof(Details), new { no = form.StudentNo });
                }

                // The version proves which copy of the student this edit started from. If someone
                // else saved in between, BC answers CONFLICT instead of silently overwriting them.
                changes["version"] = form.Version;
                var saved = await _bc.UpdateStudentAsync(form.StudentNo, changes, ct);

                TempData["Success"] = $"Changes saved for {saved.FullName}.";
                return RedirectToAction(nameof(Details), new { no = saved.StudentNo });
            }
        }
        catch (BcBusinessException ex) when (ex.IsNotFound)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("StudentNotFound", form.StudentNo);
        }
        catch (BcBusinessException ex)
        {
            if (ex.IsConflict) ViewData["Conflict"] = true;
            AddBusinessErrors(ex);
        }
        catch (BcUpstreamException ex)
        {
            _log.LogError(ex, "Could not save student {StudentNo} (reference {Reference})", form.StudentNo, HttpContext.TraceIdentifier);
            ModelState.AddModelError(string.Empty, FriendlyUpstreamMessage());
        }

        await LoadLookupsAsync(form, ct);
        return View(form);
    }

    // ---------------------------------------------------------------------------------
    // Fee statement (PDF)
    // ---------------------------------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> FeeStatement(string no, DateOnly? fromDate, DateOnly? toDate, bool inline = false, CancellationToken ct = default)
    {
        if (fromDate is not null && toDate is not null && fromDate > toDate)
        {
            TempData["Error"] = "The start date must not be after the end date.";
            return RedirectToAction(nameof(Details), new { no });
        }

        try
        {
            var file = await _bc.GetFeeStatementAsync(no, fromDate, toDate, ct);

            // Financial data: tell browsers and proxies not to keep a copy.
            Response.Headers.CacheControl = "no-store";

            // With a file name the browser SAVES the PDF; without one it SHOWS it in the tab.
            return inline
                ? File(file.Content, "application/pdf")
                : File(file.Content, "application/pdf", file.FileName);
        }
        catch (BcBusinessException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Details), new { no });
        }
        catch (BcUpstreamException ex)
        {
            _log.LogError(ex, "Could not get the fee statement for {StudentNo} (reference {Reference})", no, HttpContext.TraceIdentifier);
            TempData["Error"] = FriendlyUpstreamMessage();
            return RedirectToAction(nameof(Details), new { no });
        }
    }

    // ---------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------

    /// <summary>
    /// Puts the nationality and county lists where the form view can find them (ViewData is a
    /// small bag of values a controller hands to its view). If BC cannot supply them, the form
    /// still works: the dropdowns are just empty.
    /// </summary>
    private async Task LoadLookupsAsync(StudentFormModel? current, CancellationToken ct)
    {
        var nationalities = new List<SelectListItem>();
        var counties = new List<SelectListItem>();
        try
        {
            var lookups = await _bc.GetLookupsAsync(ct);
            nationalities = lookups.Nationalities.Select(l => new SelectListItem($"{l.Name} ({l.Code})", l.Code)).ToList();
            counties = lookups.Counties.Select(l => new SelectListItem($"{l.Name} ({l.Code})", l.Code)).ToList();
        }
        catch (Exception ex) when (ex is BcUpstreamException or BcBusinessException)
        {
            _log.LogWarning(ex, "Could not load the nationality and county lists");
        }

        // Older records may hold a code that is not in the list: keep it selectable.
        if (!string.IsNullOrEmpty(current?.Nationality) && nationalities.All(i => i.Value != current.Nationality))
            nationalities.Insert(0, new SelectListItem(current.Nationality, current.Nationality));
        if (!string.IsNullOrEmpty(current?.County) && counties.All(i => i.Value != current.County))
            counties.Insert(0, new SelectListItem(current.County, current.County));

        ViewData["Nationalities"] = nationalities;
        ViewData["Counties"] = counties;
    }

    /// <summary>Shows BC's messages next to the matching inputs ("firstName" belongs to the FirstName input).</summary>
    private void AddBusinessErrors(BcBusinessException ex)
    {
        if (ex.Fields.Count == 0)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return;
        }

        foreach (var (field, message) in ex.Fields)
            ModelState.AddModelError(ToPascalCase(field), message);
        ModelState.AddModelError(string.Empty, ex.Message);
    }

    private string FriendlyUpstreamMessage() =>
        $"The student system (Business Central) could not complete the request. Please try again. (Reference: {HttpContext.TraceIdentifier})";

    private static string ToPascalCase(string name) =>
        name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
}