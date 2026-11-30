using System.ComponentModel.DataAnnotations;

namespace student_portal_api_cs.Services.BusinessCentral;

/// <summary>
/// The settings needed to reach Business Central. They come from the "BusinessCentral"
/// section of appsettings.json. The password is NOT kept in that file: it lives in
/// "user secrets" on your computer (see the guide).
/// </summary>
public sealed class BcOptions
{
    public const string SectionName = "BusinessCentral";

    /// <summary>Address of BC's SOAP port, for example http://xxx.xxx.xxx.xxx:6047</summary>
    [Required(ErrorMessage = "BusinessCentral:BaseUrl is not set.")]
    [Url(ErrorMessage = "BusinessCentral:BaseUrl must be a full address such as http://xxx.xxx.xxx.xxx:6047")]
    public string BaseUrl { get; set; } = "";

    [Required] public string Instance { get; set; } = "BC200";
    [Required] public string Company { get; set; } = "TEST";
    [Required] public string Service { get; set; } = "DWStudentService";

    [Required(ErrorMessage = "BusinessCentral:User is not set (use user-secrets).")]
    public string User { get; set; } = "";

    [Required(ErrorMessage = "BusinessCentral:Password is not set (use user-secrets).")]
    public string Password { get; set; } = "";
}