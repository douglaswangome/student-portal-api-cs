using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using student_portal_api_cs.Models;

namespace student_portal_api_cs.Controllers;

// The template's Index and Privacy pages are gone: the app opens on Students > Index.
// What remains is the page ASP.NET shows when an unexpected error escapes (see Program.cs).
public class HomeController : Controller
{
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}