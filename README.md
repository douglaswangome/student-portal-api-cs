# Student Registry (ASP.NET Core MVC + Business Central)

A small, production-style **Student Registry** web application built with **ASP.NET Core 8 MVC** and **Razor Views**. It talks to a **Microsoft Dynamics 365 Business Central** backend via a SOAP web service to list, create, edit, and view students, and to generate fee-statement PDFs.

---

## Tech Stack

| Component | Version / Package | What it does in this app |
|-----------|-------------------|---------------------------|
| **.NET SDK** | 8.0 (LTS) | Runtime, compiler, `dotnet` CLI. |
| **ASP.NET Core** | `Microsoft.NET.Sdk.Web` (built-in) | Web server (Kestrel), MVC controllers, Razor views, DI, configuration, logging. |
| **Bootstrap** | 5.x (via LibMan in `wwwroot/lib`) | Responsive layout, forms, tables, buttons, badges, pagination. |
| **jQuery / jQuery Validation** | 3.x / 1.x (via LibMan) | Client-side form validation (mirrors server rules). |
| **MemoryCache** | `Microsoft.Extensions.Caching.Memory` (built-in) | Caches nationality / county dropdown lists for 1 hour to avoid repeated BC calls. |
| **System.Text.Json** | Built-in | Serialises/deserialises the JSON payloads BC returns inside SOAP envelopes. |
| **User Secrets** | `Microsoft.Extensions.Configuration.UserSecrets` (built-in) | Keeps the BC password out of source control (see *Managing Sensitive Config* below). |

> **No Entity Framework, no SQL Server, no identity framework** — the only data store is Business Central.

---

## Project Structure

```
student-portal-api-cs/
├── Controllers/
│   ├── HomeController.cs          # Only the error page (unhandled exceptions land here)
│   └── StudentsController.cs      # All student actions: list, search, details, create, edit, fee statement
├── Helpers/
│   └── StudentDisplay.cs          # Small view helpers: date formatting, age, status badge CSS, search highlighting
├── Models/
│   ├── ErrorViewModel.cs          # Data for the error page (request ID)
│   ├── PhoneDigitsAttribute.cs    # Custom validation: 9–15 digits after stripping spaces/dashes/brackets
│   ├── StudentFormModel.cs        # Form model + validation + conversion to/from BC payloads
│   └── StudentViewModels.cs       # View models for list page, details page, and pager partial
├── Services/BusinessCentral/      # Everything that talks to BC
│   ├── BcOptions.cs               # Strongly-typed config section (BaseUrl, Instance, Company, Service, User, Password)
│   ├── BcClient.cs                # SOLE HTTP client: builds SOAP envelopes, calls BC, parses JSON replies
│   ├── BcExceptions.cs            # BcBusinessException (safe for users) + BcUpstreamException (logs only)
│   └── BcModels.cs                # Records that mirror BC's JSON: StudentDto, StudentPage, Lookups, FeeStatementFile
├── Views/
│   ├── Students/
│   │   ├── Index.cshtml           # Searchable, paginated table + "Register" button
│   │   ├── Details.cshtml         # ID card + contact grid + fee-statement form
│   │   ├── Create.cshtml / Edit.cshtml  # Both render the shared _Form partial
│   │   ├── _Form.cshtml           # The actual form fields (identity, origin, contact)
│   │   └── _Pager.cshtml          # Pagination links partial
│   ├── Shared/
│   │   ├── _Layout.cshtml         # Master page: header, Bootstrap, site.css, scripts
│   │   ├── Error.cshtml           # Friendly error page with request ID
│   │   ├── StudentNotFound.cshtml # 404 when a student number doesn't exist
│   │   ├── Unavailable.cshtml     # Shown when BC is down / unreachable
│   │   └── _ValidationScriptsPartial.cshtml  # Loads jQuery validation scripts
│   ├── _ViewImports.cshtml        # Brings in namespaces + tag helpers for all views
│   └── _ViewStart.cshtml          # Sets default layout to _Layout.cshtml
├── wwwroot/
│   ├── css/site.css               # Custom design system (ink-blue header, paper background, brass accent)
│   ├── js/site.js                 # Tiny helpers: auto-submit page-size dropdown, search-field "/" shortcut
│   └── lib/                       # Bootstrap, jQuery, jQuery Validation (managed by LibMan)
├── appsettings.json               # Non-secret config (BaseUrl left empty; password left empty)
├── appsettings.Development.json   # Dev-only logging overrides
├── Program.cs                     # App entry point: DI setup, HTTP client with Basic Auth, middleware pipeline, routing
├── student-portal-api-cs.csproj   # Project file: .NET 8, nullable, implicit usings, UserSecretsId
└── Properties/launchSettings.json # Launch profiles (http/https/IIS Express)
```

### Key Files at a Glance

| File | Purpose |
|------|---------|
| `Program.cs` | Registers MVC, MemoryCache, `BcOptions` (with validation), `HttpClient<BcClient>` (injects Basic Auth header), sets up middleware pipeline and default route `/Students`. |
| `appsettings.json` | Holds **non-sensitive** BC settings (`Instance`, `Company`, `Service`, empty `BaseUrl`). **Never put passwords here.** |
| `BcOptions.cs` | Strongly-typed config with `[Required]` and `[Url]` attributes; validated at startup (`ValidateOnStart`). |
| `BcClient.cs` | **The only place that touches BC.** Builds SOAP XML envelopes, POSTs to BC's Codeunit endpoint, parses the JSON inside `return_value`, maps errors to typed exceptions. |
| `StudentsController.cs` | Thin controller: calls `BcClient`, handles exceptions, prepares view models, loads lookup dropdowns. |
| `StudentFormModel.cs` | Form + validation attributes + `ToCreatePayload()` / `ToChangedPayload()` — converts form data to the exact JSON keys BC expects. |
| `site.css` | Complete custom theme (CSS variables, no Bootstrap overrides beyond variables). Includes a "registration moment" animation on the details page. |

---

## How the App Works (End-to-End Flow)

### 1. User opens the site (`GET /`)
- `Program.cs` default route → `StudentsController.Index()`
- `Index` calls `BcClient.ListStudentsAsync(search=null, page=1, pageSize=25)`
- `BcClient` builds a SOAP envelope for the AL procedure `ListStudents`, sends it via the pre-configured `HttpClient` (which already carries the Basic Auth header)
- BC returns a SOAP envelope; `BcClient` extracts `return_value` JSON → deserialises to `StudentPage`
- Controller wraps it in `StudentListViewModel` → `Views/Students/Index.cshtml` renders the table

### 2. User searches (`GET /Students?q=smith`)
- Same `Index` action, but `searchText = "smith"` (minimum 2 chars)
- BC filters server-side; results paginated

### 3. User clicks a row → Details (`GET /Students/Details?no=S1234`)
- `Details` calls `BcClient.GetStudentAsync("S1234")`
- Returns `StudentDto` → `StudentDetailsViewModel` → `Details.cshtml` shows ID card, personal/contact grids, fee-statement form

### 4. Register a student (`GET /Students/Create` → `POST /Students/Create`)
- `GET Create`: loads nationalities/counties via `BcClient.GetLookupsAsync()` (cached 1 hour) → `_Form.cshtml`
- `POST Create`: model validation runs (`StudentFormModel` attributes + `IValidatableObject`)
- If valid: `form.ToCreatePayload()` → dictionary → `BcClient.RegisterStudentAsync()`
- BC returns the created student (with `StudentNo` and `Version`) → redirect to `Details` with `TempData["Registered"]` for the "registration moment" animation

### 5. Edit a student (`GET /Students/Edit?no=S1234` → `POST /Students/Edit`)
- `GET Edit`: fetches current student, `StudentFormModel.FromStudent()` populates form, loads lookups
- `POST Edit`: fetches original again, `form.ToChangedPayload(original)` computes **only changed fields**, adds `version` for optimistic concurrency → `BcClient.UpdateStudentAsync()`
- If BC returns `CONFLICT` (someone else edited), shows conflict UI; otherwise redirect to `Details`

### 6. Fee Statement (`GET /Students/FeeStatement?no=S1234&fromDate=...&toDate=...`)
- Calls `BcClient.GetFeeStatementAsync()` → runs BC report "Student Fee Statement 2"
- Returns Base64 PDF → `BcClient` validates it starts with `%PDF-` → `File()` result (download or inline)

---

## Managing Sensitive Config with `dotnet user-secrets`

### Why?
`appsettings.json` is **committed to Git**. Passwords, API keys, and real BC URLs must **never** go there. User Secrets stores them in a **local `secrets.json` file outside the repo** (`%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json` on Windows).

### How it works in this repo
1. `.csproj` declares `<UserSecretsId>5dd54fee-8460-45c0-bf06-b60b7aa96d9e</UserSecretsId>`
2. `Program.cs` calls `WebApplication.CreateBuilder(args)` — this **automatically** adds the User Secrets configuration source **only in Development**
3. `builder.Configuration.GetSection("BusinessCentral")` merges:
   - `appsettings.json` (base values)
   - `appsettings.Development.json` (dev overrides)
   - **User Secrets (highest priority in Dev)**
4. `BcOptions` binds the merged section; `ValidateOnStart` crashes at startup if `BaseUrl`, `User`, or `Password` are still empty

### Required Secrets — run these once after cloning

```bash
# Base URL of your BC SOAP endpoint (include http:// or https://)
dotnet user-secrets set "BusinessCentral:BaseUrl" "http://YOUR_BC_HOST:6047"

# BC username (often a web service access key user)
dotnet user-secrets set "BusinessCentral:User" "YOUR_WS_USER"

# BC password / web service access key
dotnet user-secrets set "BusinessCentral:Password" "YOUR_WS_PASSWORD"
```

> The other keys (`Instance`, `Company`, `Service`) have defaults in `appsettings.json` and rarely need overriding.

### Verify
```bash
dotnet user-secrets list
# Should show all three keys with your values
```

---

## Getting Started (Local Setup)

### Prerequisites
- **.NET 8 SDK** ([download](https://dotnet.microsoft.com/download/dotnet/8.0))
- Access to a **Business Central** instance with the `DWStudentService` Codeunit published as a SOAP web service

### Steps

```bash
# 1. Clone (or open the folder)
cd student-portal-api-cs

# 2. Restore NuGet packages
dotnet restore

# 3. Configure secrets (see section above)
dotnet user-secrets set "BusinessCentral:BaseUrl" "http://YOUR_BC_HOST:6047"
dotnet user-secrets set "BusinessCentral:User" "YOUR_WS_USER"
dotnet user-secrets set "BusinessCentral:Password" "YOUR_WS_PASSWORD"

# 4. Run
dotnet run
```

The app starts on **http://localhost:5286** (HTTP) and **https://localhost:7158** (HTTPS) per `launchSettings.json`. It opens directly to the Students list.

---

## Current MVP Scope & Known Limitations

### Working (MVP)
- [x] Searchable, paginated student list (server-side search via BC)
- [x] Student details page with ID card, personal/contact grids
- [x] Register new student (full validation, BC creates record)
- [x] Edit student (optimistic concurrency via `version`, partial updates)
- [x] Fee-statement PDF generation (date range optional, download or inline)
- [x] Nationality / County dropdowns (cached 1 hour)
- [x] Friendly error pages: 404 (not found), BC unavailable, validation errors
- [x] "Registration moment" animation on details after create
- [x] Responsive design (mobile-friendly table, stacked detail sections)
- [x] Accessible markup (ARIA labels, semantic HTML, focus styles, reduced-motion support)

### Placeholders / Future Improvements
- [ ] **Authentication / Authorization** — currently none; anyone with the URL can register/edit
- [ ] **Unit / Integration tests** — no test project yet
- [ ] **Dockerfile / CI pipeline** — not included
- [ ] **Logging to Seq / Serilog / Azure Monitor** — only console logging configured
- [ ] **Rate limiting / resilience policies** (Polly) — `HttpClient` has a 60 s timeout only
- [ ] **Export student list to CSV/Excel**
- [ ] **Bulk import** from spreadsheet
- [ ] **Audit trail** UI (BC has the data; no surface yet)

---

## Quick Reference: Common Commands

| Task | Command |
|------|---------|
| Run (dev) | `dotnet run` |
| Build (release) | `dotnet build -c Release` |
| Publish (self-contained) | `dotnet publish -c Release -r win-x64 --self-contained` |
| List secrets | `dotnet user-secrets list` |
| Remove a secret | `dotnet user-secrets remove "BusinessCentral:Password"` |
| Clear all secrets | `dotnet user-secrets clear` |
| Watch for changes (hot reload) | `dotnet watch` |

---

## License
Internal / educational use. Adapt freely for your own BC-backed portals.