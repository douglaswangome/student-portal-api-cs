using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace student_portal_api_cs.Services.BusinessCentral;

/// <summary>
/// The ONLY class that talks to Business Central.
///
/// How it works, in one paragraph: BC exposes our AL code as a SOAP web service. A SOAP
/// call is an HTTP POST whose body is an XML "envelope" naming the AL procedure to run
/// (for example ListStudents) and its parameters. BC answers with another envelope whose
/// return_value is a piece of JSON text. This class builds the envelope, sends it, and turns
/// the JSON back into C# objects. Controllers just call ordinary methods like GetStudentAsync.
/// </summary>
public sealed class BcClient
{
    // "Web" defaults: JSON names are camelCase and matched without caring about upper/lower case.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly XNamespace SoapNs = "http://schemas.xmlsoap.org/soap/envelope/";

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<BcClient> _log;
    private readonly string _endpoint;
    private readonly XNamespace _serviceNs;

    // The three parameters are handed over automatically ("dependency injection"): .NET sees
    // what this constructor asks for and supplies it. We never write "new BcClient(...)" ourselves.
    public BcClient(HttpClient http, IOptions<BcOptions> options, IMemoryCache cache, ILogger<BcClient> log)
    {
        _http = http;
        _cache = cache;
        _log = log;

        var o = options.Value;
        _endpoint = $"{o.BaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(o.Instance)}/WS/" +
                    $"{Uri.EscapeDataString(o.Company)}/Codeunit/{Uri.EscapeDataString(o.Service)}";
        _serviceNs = $"urn:microsoft-dynamics-schemas/codeunit/{o.Service}";
    }

    // ------------------------------------------------------------------------------------
    // The operations the portal needs. Each one is a single call to an AL procedure.
    // The parameter names and their ORDER must match the AL procedure exactly.
    // ------------------------------------------------------------------------------------

    public async Task<StudentPage> ListStudentsAsync(string? search, int page, int pageSize, CancellationToken ct)
    {
        var data = await CallAsync("ListStudents",
        [
            ("search", search ?? ""),
            ("skip", ((page - 1) * pageSize).ToString(CultureInfo.InvariantCulture)),
            ("top", pageSize.ToString(CultureInfo.InvariantCulture)),
        ], ct);
        return Deserialize<StudentPage>(data);
    }

    public async Task<StudentDto> GetStudentAsync(string studentNo, CancellationToken ct)
    {
        var data = await CallAsync("GetStudent", [("studentNo", studentNo)], ct);
        return Deserialize<StudentDto>(data);
    }

    public async Task<StudentDto> RegisterStudentAsync(Dictionary<string, string> fields, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(fields, JsonOptions);
        var data = await CallAsync("RegisterStudent", [("payload", payload)], ct);
        return Deserialize<StudentDto>(data);
    }

    /// <summary>Send only the fields that changed, plus "version" (see StudentFormModel).</summary>
    public async Task<StudentDto> UpdateStudentAsync(string studentNo, Dictionary<string, string> fields, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(fields, JsonOptions);
        var data = await CallAsync("UpdateStudent", [("studentNo", studentNo), ("payload", payload)], ct);
        return Deserialize<StudentDto>(data);
    }

    /// <summary>Nationalities and counties for the dropdowns. They rarely change, so keep them for an hour.</summary>
    public async Task<Lookups> GetLookupsAsync(CancellationToken ct)
    {
        var lookups = await _cache.GetOrCreateAsync("bc-lookups", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            var data = await CallAsync("GetLookups", [], ct);
            return Deserialize<Lookups>(data);
        });
        return lookups!;
    }

    /// <summary>Runs BC's "Student Fee Statement 2" report and returns the PDF. Dates are optional.</summary>
    public async Task<FeeStatementFile> GetFeeStatementAsync(string studentNo, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var data = await CallAsync("GetFeeStatement",
        [
            ("studentNo", studentNo),
            ("fromDate", from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? ""),
            ("toDate", to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? ""),
        ], ct);

        var base64 = data.GetProperty("base64").GetString() ?? "";
        byte[] pdf;
        try
        {
            pdf = Convert.FromBase64String(base64);
        }
        catch (FormatException ex)
        {
            throw new BcUpstreamException("protocol", "the fee statement is not valid Base64", ex);
        }

        // Every PDF starts with the five characters "%PDF-". If these are missing, BC sent
        // something else, and the user must not be handed a broken file.
        if (pdf.Length < 5 || Encoding.ASCII.GetString(pdf, 0, 5) != "%PDF-")
            throw new BcUpstreamException("protocol", $"the fee statement is not a PDF ({pdf.Length} bytes)");

        var name = data.TryGetProperty("fileName", out var n) ? n.GetString() : null;
        return new FeeStatementFile(SafeFileName(name), pdf);
    }

    // ------------------------------------------------------------------------------------
    // Plumbing: how one SOAP call is made.
    // ------------------------------------------------------------------------------------

    /// <summary>
    /// Runs one AL procedure and returns the "data" part of its JSON answer.
    /// Throws BcBusinessException for problems our AL code reported on purpose, and
    /// BcUpstreamException for everything else that can go wrong.
    /// </summary>
    private async Task<JsonElement> CallAsync(string operation, (string Name, string Value)[] parameters, CancellationToken ct)
    {
        // 1) Build the XML envelope. XElement takes care of escaping &, <, > and quotes for us.
        var call = new XElement(_serviceNs + operation);
        foreach (var (name, value) in parameters)
            call.Add(new XElement(_serviceNs + name, value));

        var envelope = new XElement(SoapNs + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soap", SoapNs),
            new XElement(SoapNs + "Body", call));

        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml"),
        };
        request.Headers.TryAddWithoutValidation("SOAPAction", $"{_serviceNs.NamespaceName}:{operation}");

        // 2) Send it.
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new BcUpstreamException("timeout", "Business Central did not answer in time", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new BcUpstreamException("unavailable", ex.Message, ex);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new BcUpstreamException("auth", $"BC answered HTTP {(int)response.StatusCode}");

            // 3) Read the reply envelope.
            XDocument reply;
            try
            {
                reply = XDocument.Parse(text);
            }
            catch (XmlException ex)
            {
                throw new BcUpstreamException("protocol", $"HTTP {(int)response.StatusCode} with a reply that is not XML", ex);
            }

            // BC reports unexpected AL errors (permissions, runtime errors) as a SOAP "fault".
            var fault = reply.Descendants().FirstOrDefault(e => e.Name.LocalName == "faultstring");
            if (fault is not null)
                throw new BcUpstreamException("fault", fault.Value.Trim());

            var returnValue = reply.Descendants().FirstOrDefault(e => e.Name.LocalName == "return_value")?.Value;
            if (returnValue is null)
                throw new BcUpstreamException("protocol", $"HTTP {(int)response.StatusCode} with no return_value");

            // 4) The return value is JSON: {"ok":true,"data":...} or {"ok":false,"error":{...}}
            try
            {
                using var json = JsonDocument.Parse(returnValue);
                var root = json.RootElement;

                if (root.GetProperty("ok").GetBoolean())
                    return root.GetProperty("data").Clone(); // Clone: the document is disposed when we leave

                var error = root.GetProperty("error");
                var fields = new Dictionary<string, string>();
                if (error.TryGetProperty("fields", out var f) && f.ValueKind == JsonValueKind.Object)
                    foreach (var field in f.EnumerateObject())
                        fields[field.Name] = field.Value.GetString() ?? "";

                throw new BcBusinessException(
                    error.GetProperty("code").GetString() ?? "ERROR",
                    error.GetProperty("message").GetString() ?? "Business Central rejected the request.",
                    fields);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                _log.LogError(ex, "Unexpected JSON from Business Central operation {Operation}", operation);
                throw new BcUpstreamException("protocol", "return_value is not the expected JSON", ex);
            }
        }
    }

    private static T Deserialize<T>(JsonElement data)
    {
        try
        {
            return data.Deserialize<T>(JsonOptions)
                   ?? throw new BcUpstreamException("protocol", $"empty {typeof(T).Name}");
        }
        catch (JsonException ex)
        {
            throw new BcUpstreamException("protocol", $"cannot read {typeof(T).Name}: {ex.Message}", ex);
        }
    }

    /// <summary>Keeps letters, digits, dots, dashes and underscores only, so the name is safe in a download header.</summary>
    private static string SafeFileName(string? name)
    {
        var cleaned = new string((name ?? "").Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-').ToArray())
            .Trim('-', '.');
        return cleaned.Length == 0 ? "fee-statement.pdf" : cleaned;
    }
}