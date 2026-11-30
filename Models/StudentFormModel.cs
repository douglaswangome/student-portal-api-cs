using System.ComponentModel.DataAnnotations;
using System.Globalization;
using student_portal_api_cs.Services.BusinessCentral;

namespace student_portal_api_cs.Models;

/// <summary>
/// What the Register and Edit forms post back. The [attributes] on each property are the
/// validation rules: ASP.NET Core checks them for us after the form is posted, and the
/// browser checks the same rules before posting (that is what the jQuery validation scripts do).
///
/// Business Central repeats the important checks in AL and has the final say.
/// </summary>
public sealed class StudentFormModel : IValidatableObject
{
    // Hidden fields: empty when registering, filled in when editing.
    public string? StudentNo { get; set; }
    public string? Version { get; set; }

    [Display(Name = "First name")]
    [Required(ErrorMessage = "First name is required.")]
    [StringLength(30, ErrorMessage = "First name can be at most {1} characters.")]
    public string? FirstName { get; set; }

    [Display(Name = "Middle name")]
    [StringLength(30, ErrorMessage = "Middle name can be at most {1} characters.")]
    public string? MiddleName { get; set; }

    [Display(Name = "Last name")]
    [Required(ErrorMessage = "Last name is required.")]
    [StringLength(30, ErrorMessage = "Last name can be at most {1} characters.")]
    public string? LastName { get; set; }

    [Required(ErrorMessage = "Choose a gender.")]
    [RegularExpression("^(Male|Female)$", ErrorMessage = "Choose Male or Female.")]
    public string? Gender { get; set; }

    [Display(Name = "Date of birth")]
    [Required(ErrorMessage = "Date of birth is required.")]
    [DataType(DataType.Date)]
    public DateOnly? DateOfBirth { get; set; }

    [Display(Name = "ID number")]
    [Required(ErrorMessage = "ID number is required.")]
    [StringLength(20, ErrorMessage = "ID number can be at most {1} characters.")]
    public string? IdNumber { get; set; }

    public string? Nationality { get; set; }
    public string? County { get; set; }

    // Spaces, dashes and brackets are removed as soon as the value arrives (see StripPhone),
    // so "0712 345-678" and "0712345678" are treated the same.
    //
    // [RegularExpression] is deliberately LENIENT because the browser applies it to exactly what
    // the person typed, spaces included. [PhoneDigits] is the strict rule (9 to 15 digits), checked
    // by the server on the cleaned number.
    private const string LoosePhonePattern = @"^\+?[0-9\s\-()]{9,25}$";
    private const string PhoneMessage = "Enter a valid phone number, for example 0712345678 or +254712345678.";

    private string? _phone;
    private string? _alternatePhone;

    [Required(ErrorMessage = "Phone number is required.")]
    [RegularExpression(LoosePhonePattern, ErrorMessage = PhoneMessage)]
    [PhoneDigits(ErrorMessage = PhoneMessage)]
    public string? Phone
    {
        get => _phone;
        set => _phone = StripPhone(value);
    }

    [Display(Name = "Alternate phone")]
    [RegularExpression(LoosePhonePattern, ErrorMessage = PhoneMessage)]
    [PhoneDigits(ErrorMessage = PhoneMessage)]
    public string? AlternatePhone
    {
        get => _alternatePhone;
        set => _alternatePhone = StripPhone(value);
    }

    [RegularExpression(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", ErrorMessage = "Enter a valid email address.")]
    public string? Email { get; set; }

    [Display(Name = "Postal address")]
    [StringLength(100, ErrorMessage = "Postal address can be at most {1} characters.")]
    public string? PostalAddress { get; set; }

    /// <summary>Rules that involve more than one value, or that attributes cannot express.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DateOfBirth is { } dob)
        {
            if (dob > DateOnly.FromDateTime(DateTime.Today))
                yield return new ValidationResult("Date of birth cannot be in the future.", [nameof(DateOfBirth)]);
            else if (dob < new DateOnly(1900, 1, 1))
                yield return new ValidationResult("Date of birth is too far in the past.", [nameof(DateOfBirth)]);
        }
    }

    // ---------------------------------------------------------------------------------
    // Converting between the form and what Business Central understands.
    // ---------------------------------------------------------------------------------

    public static StudentFormModel FromStudent(StudentDto s) => new()
    {
        StudentNo = s.StudentNo,
        Version = s.Version,
        FirstName = s.FirstName,
        MiddleName = s.MiddleName,
        LastName = s.LastName,
        Gender = s.Gender,
        DateOfBirth = DateOnly.TryParseExact(s.DateOfBirth, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var dob) ? dob : null,
        IdNumber = s.IdNumber,
        Nationality = s.Nationality,
        County = s.County,
        Phone = s.Phone,
        AlternatePhone = s.AlternatePhone,
        Email = s.Email,
        PostalAddress = s.PostalAddress,
    };

    /// <summary>Registering a new student: send every field that has a value.</summary>
    public Dictionary<string, string> ToCreatePayload() =>
        Fields().Where(f => f.Value.Length > 0).ToDictionary(f => f.Key, f => f.Value);

    /// <summary>
    /// Editing: send ONLY the fields the person changed, plus the version. This way an older
    /// student with some empty fields can still have, say, a phone number corrected.
    /// </summary>
    public Dictionary<string, string> ToChangedPayload(StudentDto original)
    {
        var before = FromStudent(original).Fields().ToDictionary(f => f.Key, f => f.Value);
        var changed = Fields()
            .Where(f => before[f.Key] != f.Value)
            .ToDictionary(f => f.Key, f => f.Value);
        return changed;
    }

    /// <summary>Every editable value, trimmed and shaped the way BC stores it.</summary>
    private IEnumerable<KeyValuePair<string, string>> Fields()
    {
        yield return new("firstName", Clean(FirstName));
        yield return new("middleName", Clean(MiddleName));
        yield return new("lastName", Clean(LastName));
        yield return new("gender", Clean(Gender));
        yield return new("dateOfBirth", DateOfBirth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "");
        yield return new("idNumber", Clean(IdNumber).ToUpperInvariant());
        yield return new("nationality", Clean(Nationality).ToUpperInvariant());
        yield return new("county", Clean(County).ToUpperInvariant());
        yield return new("phone", Clean(Phone));
        yield return new("alternatePhone", Clean(AlternatePhone));
        yield return new("email", Clean(Email).ToLowerInvariant());
        yield return new("postalAddress", Clean(PostalAddress));
    }

    private static string Clean(string? value) => value?.Trim() ?? "";

    private static string? StripPhone(string? value) =>
        value is null ? null : new string(value.Where(c => c is not (' ' or '-' or '(' or ')')).ToArray());
}