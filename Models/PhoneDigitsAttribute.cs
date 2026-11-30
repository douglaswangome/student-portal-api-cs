using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace student_portal_api_cs.Models;

/// <summary>
/// A custom validation rule: an optional "+", then 9 to 15 digits. It runs on the value AFTER
/// spaces, dashes and brackets have been removed. Write [PhoneDigits] above a property to use it.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class PhoneDigitsAttribute : ValidationAttribute
{
    private static readonly Regex Pattern = new(@"^\+?[0-9]{9,15}$");

    // Empty values are fine here: [Required] decides whether a value must be present.
    public override bool IsValid(object? value) =>
        value is not string text || text.Length == 0 || Pattern.IsMatch(text);
}