namespace student_portal_api_cs.Services.BusinessCentral;

// These "records" describe the JSON that our AL code sends back. A record is a short way to
// declare a class that just holds data. The names match the JSON (firstName -> FirstName).

public sealed record StudentDto(
    string StudentNo,
    string FirstName,
    string MiddleName,
    string LastName,
    string FullName,
    string Gender,
    string DateOfBirth, // "2005-03-14", or "" when BC has none
    string IdNumber,
    string Nationality,
    string NationalityName,
    string County,
    string CountyName,
    string Phone,
    string AlternatePhone,
    string Email,
    string UniversityEmail,
    string PostalAddress,
    string Status,
    string DateRegistered, // "2026-11-10", or ""
    string Version); // BC's "last changed" stamp, used to detect edit conflicts

public sealed record StudentPage(int Total, int Skip, int Top, List<StudentDto> Items);

public sealed record LookupItem(string Code, string Name);

public sealed record Lookups(List<LookupItem> Nationalities, List<LookupItem> Counties);

/// <summary>A generated PDF, ready to send to the browser.</summary>
public sealed record FeeStatementFile(string FileName, byte[] Content);