# Security Notes

Findings from a whole-branch security review of the backend foundation, plus two
findings raised earlier against the infrastructure layer.

**None of these are fully fixed** (the High item is partly resolved). They are recorded so that whoever builds on this
template decides deliberately rather than inheriting them unknowingly. Each entry
says what the actual exposure is, and why it was left alone.

Two things worth knowing before reading:

- Several findings are properties of the **existing CAS platform** that this
  template deliberately carries forward. Changing them is a platform migration
  affecting every system that reads the shared super-application database — not a
  change this template can make on its own.
- A separate list at the end records what the review checked and found **clean**.
  That half matters too: it tells you which attack surfaces have already been
  looked at, so you do not spend the effort twice.

---

## High

### `user_access` revocation is only partly effective (partly resolved 2026-11-20)

**Resolved:** access now reads the `app.*` tables (ADR 0005). Every `[HasPermission]`
request queries `app.UserAccess` and the grants through `CurrentUser`
(`UserAccess` -> `UserAccessTypes` -> `UserAccessTypePermissions` -> `Permissions`, every
row `IsActive`), once per request and not cached across requests. Deactivating a grant,
an access type or a permission therefore takes effect on the caller's next request, even
while their token is still alive.

**What remains:**

- For an **employee** login, deactivating every grant does not revoke access: with no
  active row the user is treated as Agent ("no row = Agent", App_Schema section 2.4) and
  keeps the Agent permissions. A client or unknown login with no active row gets nothing.
- Offboarding still depends on the login's `is_active`. Only employee resolution
  (`EmployeeIdForUserAsync`: the Agent fallback, self-reach, team and department reach) reads
  it. An inactive login that still has active grants keeps those permissions, because the grant
  query does not look at the login. **Deactivate the grants as well as the login.** Doing so
  does NOT lift the BR-ACC-003 senior-staff overlay: overlay membership counts every senior
  grant ever held (OM, BPM, STL), whatever `UserAccess.IsActive` and `UserAccessType.IsActive`
  say, and is keyed on the employee login rather than the employee view (security audit M1,
  `EmployeeDirectorySource.SeniorStaffCodesAsync`). A departing OM's records therefore stay
  hidden from the levels below them after offboarding.
- **Demotion cost (open question for Ralph, BR-ACC-003):** the same rule means a demoted
  ex-senior (e.g. OM to TL) stays an overlay subject for good, so ALL their records, including
  ones written after the demotion, stay hidden from the levels the overlay covered. The
  alternative (a senior-rank snapshot on each record at create time) is a module-level change.
  Deleting the old senior `UserAccess` row is the only way to lift it today, and that is a
  manual database change.

**Why the rest was not fixed:** closing it means the permission query must also check the
login's `is_active`/`is_lock_out`, and the Agent fallback needs an explicit "revoked"
state distinct from "no row". Both are decisions for the platform owner.

`docs/CONVENTIONS.md` describes the per-request check in "Access control reads the `app`
schema".

---

## Medium

### Shared `CoreAgileSystem` audience with unscoped permission strings

Tokens are issued for a shared audience rather than per-system, and permission
strings (`systemsettings.edit`) carry no system scope. A token minted for one CAS
system presents the same audience to another, and identically-named permissions
mean the same thing everywhere.

**This affects every system generated from this template** — it is the finding
with the widest blast radius here. Scoping either the audience or the permission
namespace closes it, and both are platform-level changes.

### `is_active` and `is_lock_out` do not gate permissions

Both columns are mapped by EF. The permission query (`CurrentUser`: grants -> permissions) reads
neither, so locking or deactivating an account in the super-application database does not remove
the permissions of its active grants. `is_active` is read in one place only: employee resolution
(`EmployeeDirectorySource.EmployeeIdForUserAsync`), so an inactive login loses the Agent fallback,
self-reach and team/department reach, but keeps the permissions and `All` reach of any active
grant. `is_lock_out` is read nowhere.

Closely related to the High finding above, and most cheaply fixed alongside it —
whatever handler consults `user_access` should consult these at the same time.

### AES-CBC without integrity protection on connection-string ciphertext

Stored connection strings are encrypted with AES-CBC and no MAC. CBC without
integrity is malleable: an attacker with **write** access to the
`database_connections` table can tamper with ciphertext rather than merely read
it.

This is distinct from the accepted key-placement finding below, which concerns
read access. An authenticated-encryption mode (AES-GCM) would close it, at the
cost of a migration for existing rows.

### Validation is opt-in by convention, with MVC's implicit `[Required]` suppressed

FluentValidation runs only where a validator exists, and the project disables
MVC's implicit `[Required]` inference on non-nullable reference types. A DTO
shipped without a validator is therefore **not** validated — and nothing fails
loudly to tell you so.

`verify-templates.mjs` guarantees generated modules have validators. Hand-written
DTOs have no such guarantee.

---

## Low

- **Unbounded `Search` length.** `DataTableRequest.Search` has no maximum. Paging
  is bounded, so the impact is query cost rather than result size.
- **`LoginCredential.Password` is mapped with no consumer and no `[JsonIgnore]`.**
  Confirmed at `Domain/Entities/SuperApplication/LoginCredential.cs:8`. Nothing
  currently serializes this entity, but in a Mapster-by-convention codebase a
  future projection could pick the property up silently. Either annotate it or
  drop it from the entity.
- **`TrustServerCertificate=True` is the only connection-string example given**
  (`README.md:131`, `docs/CONVENTIONS.md:232`). It disables certificate
  validation, and examples get copied into production.
- **`ICurrentUser.Email` is always null.** `CurrentUser.cs:43` reads
  `FindFirst("email")`, but `MapInboundClaims` is not set and defaults to `true`,
  so inbound `email` claims are renamed to the long `ClaimTypes.Email` URI before
  that lookup runs. The property silently returns null rather than failing.
  Fix by setting `MapInboundClaims = false` or by reading the mapped claim type.
- **No HSTS.** No `UseHsts()` anywhere in the pipeline.
- ~~`CoreTrack` literal with no rewriter~~ — **resolved.** `tools/init-project.mjs`
  now rewrites this token during instantiation (`init-project.mjs:78`).

---

## Acknowledged platform-inherited findings

Raised against the infrastructure layer and accepted without code change, because
both are properties of the existing CAS platform that this template was
explicitly designed to carry forward.

### The AES key lives beside the ciphertext it decrypts

`DbManagerEncryptionKey` is stored in `application_settings`, in the **same**
super-application database as the `database_connections` ciphertext. Anyone who
can read that database holds both halves.

The encryption therefore defends against a leaked backup or a casual `SELECT` —
not against compromise of the database itself. Relocating the key to a KMS,
DPAPI, or an environment variable would break every other CAS system reading the
same shared database.

### Decrypted secrets are returned as ordinary strings

`ApplicationSettingsService.GetValue` returns decrypted values (for example
`AzureAdClientSecret`) as plain strings with no redaction wrapper, so a careless
caller can log one. `GetRequiredValue`'s exception message also names the missing
setting.

Both shapes are inherited. This template does at least omit the reference
repository's `EnableSensitiveDataLogging()`, which was deliberately not carried
into `AddInfrastructure`.

---

## Admin role preview (ADR 0007)

An Admin may preview the system as Agent or HR Personnel by sending `X-CoreTrack-Preview`. What it
guarantees:

- The header is honoured only for a caller whose REAL access types include ADMIN. For anyone else it
  is ignored without an error, so it cannot be used to probe or to widen access.
- During a preview the effective types are only the previewed type, permissions are the preview
  type's grants intersected with the caller's real grants, and menus are intersected with the real
  menus. Record scope follows the effective types. A preview never grants more than the Admin has.
- Identity does not change: audit stamps and "own" checks still name the Admin.
- Every request that is not GET, HEAD or OPTIONS answers 409 "Preview is read-only" before an
  endpoint runs, unless the endpoint carries `[ReadDuringPreview]`.
- A test checks that ADMIN's record reach covers the reach of each previewable type. Previewing HR gives the same reach as a real HR holder: in Performance Evaluation only the evaluations whose stored department is SFR3-mapped (`ScopePolicy.DepartmentLimits`, ADR 0006 amendment of 2026-11-26), and nothing in the other record modules; the preview is read-only as ever.
- Only the length of an unrecognised header value is logged.

**Residual risk:** `[ReadDuringPreview]` is only as safe as the service behind it. The reflection test
is a whitelist: the attribute is allowed only on actions whose route template is `table` or ends in
`/table` (any other marked action fails the build's tests, whatever its name), but it cannot see what a
service does. A POST that writes and carries the attribute lets a previewing Admin write. Review every
new use of it.

## System Configuration writes need a real Admin (security audit M2, 2026-11-21)

`systemsettings.create/edit/delete` alone is not enough to change menus, access types or access
grants: every write in `SystemMenuService`, `UserAccessTypeService` and `UserAccessService` also
requires the caller's REAL access types to include ADMIN (`ICurrentUser.IsRealAdminAsync`, which
ignores any preview narrowing; 409 otherwise). In addition nobody can create a grant for
themselves or reactivate, retype, deactivate or remove their own grant (409), and a grant must
name an existing login in `app.CombinedUserInformationView` (409). So a later settings page that
reuses a `systemsettings.*` code for OM or BPM cannot become a route to ADMIN. Splitting the
access-control endpoints onto their own permission codes remains a possible later cleanup.

## Accepted by design (Plan 00, 2026-11-21)

- **Saved-signature 3-active race.** `SavedSignatureService` checks "fewer than 3 active" and then
  inserts, with no database constraint, so two simultaneous saves can leave a fourth active row. Impact
  is low (one employee's own signature images); the client disables Save while a request is in flight.
- **docx, xlsx and doc magic-byte checks prove the container type only.** A docx or xlsx is accepted if
  it is any ZIP, a doc if it is any OLE file, a pdf if it starts `%PDF-`. Content can still be hostile,
  so downloads are sent with `Content-Disposition: attachment` and `X-Content-Type-Options: nosniff`,
  and no virus scanning exists yet.
- ~~`IFileReader` is injectable outside `Application`~~ — **resolved 2026-11-21 (audit L4).** The
  reflection test now covers `Application`, `Infrastructure` and `Web.Server` (constructor and method
  parameters) and allows only `RecordFileReader`. The store and the reader are separate classes
  registered by interface only, so an `IFileStore` holder cannot cast it to `IFileReader`. A class
  that resolves `IFileReader` from `IServiceProvider` by hand is still only caught in review.
- ~~Rich text is not sanitised on the server yet~~ — **resolved (2026-11-25).**
  `HtmlRichTextSanitizer` (Infrastructure, Ganss.Xss HtmlSanitizer 11.0.26, a singleton configured once)
  implements `IRichTextSanitizer`. A module that stores rich text calls it before it validates or stores
  the value; Scorecard Supervisor Comments is the first. Allow-list: elements
  `p br strong b em i u ol ul li a table thead tbody tr th td img`; attributes `a[href]` (`http`,
  `https`, `mailto` only; `rel="noopener noreferrer"` and `target="_blank"` forced) and `img[src]` (only
  `data:image/png;base64,` and `data:image/jpeg;base64,`; any other source removes the image). No `style`, `class`, `id`, `colspan`/`rowspan`, `data-*`, event handlers or
  comments. A removed element keeps its text, except `script style template iframe object embed svg math
  noscript`, which go with their content. A value that does not start with `<p`, `<ol`, `<ul`, `<table` or
  `<img` is plain text: escaped into paragraphs, then sanitised. Counts (visible text, tables, cells, images)
  are read from the sanitised output, never the input.

  Parsing hostile HTML costs far more than its length suggests. Comment parsing recursed up to a stack
  overflow, which kills the process; attribute floods and parser repairs took minutes. So no parser sees
  a raw value until `RichText.PreCheck` (Application) passes it, in one forward-only pass (ruling R9).
  HTML must fit the editor's grammar, or it is refused as "unsupported":
  - no `<!` or `<?` anywhere;
  - every `<` starts a lowercase tag: `p br strong b em i u ol ul li a table thead tbody tr th td img span`;
  - end tags are exactly `</name>`;
  - attribute names match `[a-z][a-z0-9-]*` and are never `style` (its value would reach AngleSharp.Css:
    9.8 MB of `url(x)` took 4–5 s; ruling R11); a value, when present, is double-quoted with no `"` or
    `<` inside; at most 8 attributes per tag, with no duplicates;
  - `/>` only on `br` and `img`;
  - every end tag closes the innermost open element, and nothing is left open;
  - content model: the top level holds `p ol ul table img` and whitespace; `p li td th` and the inline
    elements hold text, inline elements, `br` and `img` (no `a` inside an `a`); `ol`/`ul` hold `li`;
    `table` holds `tbody`/`thead`, which hold `tr`, which holds `td`/`th`.

  It is refused as "too large" over 10,000,000 characters, 100 levels of nesting, or 5,000 start tags
  (void ones such as `<br>` included; for plain text, one per line and two per empty line, which becomes
  `<p><br></p>`). Plain text is not scanned as markup: it is escaped into paragraphs.

  Escaping and serialising can also make a value much larger than it arrived: 10,000,000 no-break spaces
  became 60,000,000 characters (`&nbsp;`) and allocated about 1 GB before the length check after
  sanitising refused them. So the same PreCheck pass also bounds the escaped, serialised size and refuses
  "too large" when the bound is over 10,000,000 (ruling R19), before anything escapes or parses the value.
  The bound is the raw length plus, for plain text, `&` +4, `<` `>` +3, `"` `'` +5, U+00A0 +5 and each
  line +7 (an empty line +11); for HTML, `&` +4 (no entity grows by more), `>` +3 and U+00A0 +5. For
  plain text it never counts low. For HTML it can count low by the `rel`/`target` the sanitiser adds to
  links (42 characters per `<a>`, at most about 210 KB under the 5,000-tag cap); the total-length check
  after sanitising still refuses anything over 10,000,000. Measured on the 10,000,000 U+00A0 HTML input: before, PreCheck passed and the
  sanitiser took 3.2 s and 872 MB; now PreCheck refuses it in under 10 ms with no allocation.

  The sanitiser keeps a guard for callers that skip PreCheck (`RichText.ExceedsStructure`). The guard
  refuses with an `ArgumentException`, before parsing:
  - any `<!` or `<?`;
  - more than 16 attributes in one tag, start or end tag. After `svg math select template frameset
    plaintext noscript` the tree builder decides which `<` the tokenizer reads as a tag, so the guard
    reads a tag from every later `<` + letter and `</` + letter, in one linear pass, and caps each one
    (ruling R11; `<svg><g a0 a1 …>` took 51 s at 1 MB before);
  - more than 5,000 tags;
  - more than 100 levels.

  The guard's depth and attribute counts may run high but never low. It does not refuse `style`: callers
  run PreCheck first, which does. It does not check balance or the content model,
  so hostile markup that passes it is still cleaned. A catchable exception from the parser is rethrown
  as an `ArgumentException`. A stack overflow cannot be caught, which is why comments are refused
  outright.

  The client is the second layer, for rows that may have reached the database without passing the
  server (migrated rows, direct SQL). `RichTextView` (`shared/coretrack/components/RichTextView.tsx`) runs
  stored HTML through a private DOMPurify instance with the same allow-list as the server, plus an
  `afterSanitizeAttributes` hook that applies the server's per-element rules: `href` only on `a`
  (`http`, `https`, `mailto`, with `rel` and `target` forced), `src` only on `img` and only a PNG or JPEG
  base64 data URL, and an `img` left without a source removed. It is the only sanctioned
  `dangerouslySetInnerHTML` in the client; a new place that shows stored rich text uses `RichTextView`,
  never `dangerouslySetInnerHTML` on the raw value.
- ~~Signature images are checked by prefix and length, never decoded (audit L1, deferred)~~ —
  **resolved in Plan 02 (2026-11-24).** `SignatureImage.Validate` now requires the PNG data-URL prefix,
  at most 500,000 characters, valid base64, the PNG magic bytes and an IHDR header of at most
  2000 x 1000 px (header only, pixels never decoded). The PDF renderer re-checks the size before the
  decoder and draws a blank otherwise (a decompression bomb would have cost about 2 GB per render).
  The client mirrors the caps.
- **Saved signatures can grow without bound through create/delete churn (audit L2, accepted).** Each
  employee may hold 3 active saved signatures, but deleted rows are kept as history (BR-SIG-007) and
  there is no rate limit or total cap, so "create 3, delete 3" with ~1 MB values grows
  `app.EmployeeSavedSignatures`. Revisit with a per-employee cap, rate limiting or a lower size limit
  for new signatures if it shows up in practice.
- **Preview read-only is enforced by HTTP method (audit L5, accepted).** The middleware blocks every
  non-GET/HEAD/OPTIONS request during a preview, so a GET that writes would write as the Admin. Rule:
  controllers never write on GET (no "mark as read", view tracking, audit write or email on a GET);
  reviewers check it on every new GET. A persistence-level guard (refuse SaveChanges with changes
  during a preview) and a preview-aware `IEmailSender` are the defence in depth to add when the first
  such feature arrives.

## Plan 02 residuals (security audit, 2026-11-24)

- **L2: no throttle on `POST /api/scorecards/{id}/email`, and no "not configured" message.** A Team
  Lead can re-send the to-sign email repeatedly, and a send skipped under D9 looks like success.
  Ruling: deferred to Plan 12 (queue and send log; needs a result channel on `IEmailSender`).
- **L7: dependency advisories.** A High advisory on SQLitePCLRaw (test projects only) and the
  pre-existing npm advisories are not introduced by this branch and are not fixed on it; tracked
  separately.
- **OPEN (R21, 2026-11-26): a hostile Supervisor Comment can make its PDF slow and print raw markup.**
  `RichTextPdf.RendersAsHtml` reuses `RichText.PreCheck`, including the escaped-size bound (R19). Stored
  HTML is already escaped (`&nbsp;` is 6 characters but bounded at +5, `&amp;` 5 at +4), so a comment the
  service accepted near 10 MB that is mostly entities or no-break spaces fails the PDF's check and prints
  as its raw stored string. Measured: about 3 s for 10 M spaces or `&`, and over 9 minutes for
  `<p>a` + 1,666,000 no-break spaces (1.67 MB request); QuestPDF cannot be cancelled, so each PDF
  download of that record holds a CPU core. Even before R19 the HTML path took 51 s on that input
  (QuestPDF lays out very long non-breaking runs slowly). Only a deliberately built comment reaches it:
  real comments (at most 6 × 1 MB images and 4,000 visible characters) cannot. Who can trigger it: any
  holder of `scorecard.create`; who pays: anyone in scope who downloads that record's PDF.
  Fix (not yet done): give the PDF a PreCheck mode without the R19 growth term (it parses stored HTML
  and never re-serialises it), add a test that every value the service accepts gives
  `RendersAsHtml == true`, and cap whitespace runs or the PDF's text size (next to R14, the fallback
  log).

## Plan 03 residuals (security audit, 2026-11-26)

Performance Evaluation and HR view-only (BR-PEV-011). Fixed items name what closed them; the rest are
accepted or owned by a later plan.

- **H1 (fixed): collation conflict in the HR list match.** `app.HrAccessEmails.Email` carries an
  explicit collation, so comparing it with the login email raised SQL Server error 468 (500 on every
  request). The match in `CurrentUser.HrAccessListMatch` now states `COLLATE Latin1_General_CI_AS` on
  BOTH sides, trimmed (`EF.Functions.Collate`), so it is case-insensitive whatever the database default
  is; a test pins the generated SQL text. It was not executed on SQL Server by an agent: Ralph sees a
  500 on .4 if the collation needs adjusting. The trimmed, collated comparison cannot seek the unique
  index; the table is tiny.
- **Fail mode until `app_align_3` runs:** every authenticated request answers 500 (the access lookup
  reads `app.HrAccessEmails`). It fails closed, nobody is granted HR, but the API is unusable, so
  running `Manual/app_align_3_HrAccessEmails.sql` first is a deploy precondition
  (`docs/modules/performance-evaluation.md`).
- **M1 (merge condition): the HR grant trusts `login_credentials.user_email` in the super
  application.** A listed email grants HR to whichever employee login carries it. Before merge confirm
  that column is unique, not editable by the user, and compared width-insensitively (the collation
  treats trailing spaces as equal; the match also trims). Plan 10 keys the list on EmployeeId instead.
- **M2: a list email holds the whole HR_PERSONNEL role, not just SFR3 evaluation reach.** Any grant
  HR_PERSONNEL gets later would reach list emails too. Guard:
  `ScopePolicyHrReachGuardTests.SEC_M2_HrPersonnel_ReachesNothing_OutsidePerformanceEvaluation` fails if
  any other policy gives HR reach. It reflects over the public static fields of `ScopePolicies` only,
  so the convention is: every `ScopePolicy` lives in `ScopePolicies`. A separate HR_SFR3_PEV access
  type waits for decision #2.
- **M3: R21 extends to three Performance Evaluation rich fields** (Strengths, Areas for Improvement,
  Additional Remarks), rendered synchronously on acknowledge (PDF for the signed email) as well as on
  download. Not fixed here; the open R21 item (Plan 02 residuals above) covers it.
- **M4 (fixed, both modules; Coaching closes the residual, see Plan 04 residuals): acknowledge signs the version read.** The detail carries `version`
  (`UpdatedAt ?? CreatedAt`), acknowledge requires it and answers 409 if the record changed. Residual:
  an edit committing within milliseconds of the acknowledge, between the load and the save, is not
  caught, because only `Status` is a concurrency token (the reverse order already answers 409). Closing
  it means `UpdatedAt` as a concurrency token on `scr.Scorecards` and `pev.Evaluations`; deferred.
- **L1 (fixed): `GET /template?employeeId=` leaked SFR3 membership to HR.** It now needs
  `performanceevaluation.create` (403 before any scope check).
- **L2 (fixed): the dev HR seed.** HR1@onecoredevit.com is seeded only when `@SeedDevHrEmail = 1` in
  the working-copy `app_align_3`; set 0 on production unless Ralph confirms the owner of the mailbox.
- **L3: HR reach follows `scr.DepartmentScoreSourceMap`.** Whoever edits the SFR3-metrics mapping
  changes which evaluations HR sees, retroactively (BR-PEV-011, open question (x)). Its future editor
  must be real-Admin-only.
- **L4: no throttle on `POST /api/performance-evaluations/{id}/email`.** As Scorecard L2; Plan 12.
- **L5: HR list management rules for Plan 10:** real Admin only, no adding yourself, only an existing
  employee login, every change audited.
- **L6: one cross-database view query per request.** The HR check reads the login email from the
  super-application view on each request; measure on dev.

## Plan 04 residuals (security audit, 2026-11-27)

Coaching (`cch`). Fixed items name what closed them; the rest are accepted or owned by a later plan.

- **H1 (fixed): a hostile rich-text value could make a coaching PDF slow.** Agents can reach it (they
  write the acknowledgement's two rich fields), unlike the supervisor-only authors of R21. The refuse
  fallback in `RichTextPdf` is now a bounded plain-text print (cut at 4,000 characters with
  " [...]") instead of the raw stored string, and runs of whitespace in HTML are capped at 16, because
  layout cost grew quadratically with long no-break runs (2.8 s at 200,000). A timed test uses the
  auditor's payload. This also closes R21's raw-print and slow-render exposure (Plan 02 residuals) for
  Scorecard and Performance Evaluation. Still open from R21:
  - The PDF check keeps its R19 growth term, so stored `&nbsp;`-heavy values still take the fallback
    and print as plain text without formatting.
  - Legacy plain text (not HTML) that passes the check still prints raw, up to 10 M characters. Only
    migrated or SQL-written rows can hold it; no service accepts it.
  - A 4,000-character unbroken word is one QuestPDF word (measured fast).
  - Visible effects, all modules: more than 16 consecutive spaces print collapsed in PDFs; migrated
    rich text that fails the check (for example Quill `style` attributes) prints as plain text cut at
    4,000 characters, so a long migrated log's PDF is truncated while its detail page is not.
- **M1 (fixed): lifetime cap of 20 uploads per log.** Removed attachments count, so edit, remove, add
  cannot grow a log without bound (400 on `Files`). A log edited past 20 uploads needs a new log.
  Residual: a removed attachment is a soft delete and its file stays on disk (BR-SIG-007), as for
  every module.
- **L1 / M4 (fixed for `cch`): `UpdatedAt` is a concurrency token on `cch.Sessions`**, with `Status`
  and `IsDeleted`. Two edits adding files at once, or an edit landing between an acknowledgement's
  read and save, now answer 409. Scorecard and Performance Evaluation still carry the sub-millisecond
  acknowledge race described under Plan 03 (M4): a `Status`-only token, unchanged by ruling.
- **L2 (fixed): invisible characters in upload names.** `FileUpload.DisplayName` also strips Unicode
  format characters (bidi overrides, zero-width, no-break), for every module that uploads.
- **Upload size: 70 MB.** Create and edit accept up to 70,000,000 bytes (5 PDFs of 10 MB plus two rich
  fields). IIS `maxAllowedContentLength` (default 30,000,000) must be raised to at least that; until
  then IIS refuses larger uploads itself. A devops item for the release.
- **HR under D2 has no coaching reach.** `ScopePolicies.EmployeeRecord` gives HR_PERSONNEL reach None
  and no `coaching.*` grant, so an HR-only caller gets 403 on every endpoint. The My Records menu row
  is granted to HR (BR-ACC-002), so that page answers 403 for an HR-only user until open question (d)
  is answered; a person holding HR plus another access type uses that type's grants.

## Plan 05 residuals (security audit, 2026-11-28)

PIP (`pip`). Fixed items name what closed them; the rest are accepted or owned by a later plan.

- **L2 (accepted by design, open question (ak)): an edit keeps the original signature.** A PIP edit
  (until the employee signs, BR-SIG-002) and a check-in edit keep the Supervisor or Manager
  signature and record no content history, so the signature can sit over text the signer did not
  see. Ralph to confirm, or require re-signing, or add an edit history.
- **Worst-case PIP PDF takes about 4 s.** With the document budget below, a PIP of 20 full issues
  and 3 check-ins of full-size images rendered in 4.0 to 4.4 s (1.1 s with the budget at 0); the test
  bound is 10 s. A hostile author needs `pip.create` or `pip.edit` (supervisor types only).
- **The managers dropdown needs `pip.create`; an edit needs `pip.edit`.** All `pip.edit` holders
  hold `pip.create` today, so nothing is blocked; revisit if a grant is split.
- **Oversized bodies answer a bare 413 (project-wide).** Create and edit accept 50,000,000 bytes,
  check-in add and edit 28,000,000. IIS `maxAllowedContentLength` already needs Coaching's
  70,000,000.
- **HR under D2 has no PIP reach.** As Coaching: HR_PERSONNEL holds no `pip.*` grant, so an HR-only
  caller gets 403 until open question (d) is answered.
- **H1 (fixed): one image budget per PIP document.** `RichTextPdf` now takes a per-document budget
  (`PipDocument.DocumentPixelBudget`, 96,000,000 pixels) shared by every issue, issue-detail and
  check-in note; an image past it prints the placeholder. Without it the same input took 91 s.
- **M1 (fixed): at most 26 live check-ins per PIP** (409; the add writes the PIP row, so two racing
  adds cannot both pass the count). The number is open question (ai).
- **L1 (fixed): L1 / L2 Manager** must come from the managers picker and never be the subject (400);
  an unchanged migrated value survives an edit (open question (aj)).
- **Info I1 (fixed): date range.** PIP and check-in dates outside 2000-01-01 to 2100-12-31 are 400.
- **Info I2 (fixed): acknowledge body limit.** Both acknowledge actions accept at most 1,000,000
  bytes.
- **Concurrency.** `UpdatedAt` is the only token on `pip.Sessions` and `pip.WeeklyCheckInLogs`, and
  the PIP row is written on every check-in add, acknowledge and delete. Two writes stamped with the
  same clock value do not conflict (the Plan 03 M4 granularity; not changed).

## Plan 06 residuals (security audit and final review)

Policies (`pol`) and File Manager (`fmg`). Fixed items name what closed them; the rest are accepted
with their conditions or owned by a later plan.

- **L4 (accepted with conditions): the File Manager PDF viewer frame is not sandboxed.** Chrome blocks
  sandboxed PDF blobs, so the viewer frame renders the blob without `sandbox`. The content is a
  server-verified PDF (the `%PDF-` check) shown by the browser's isolated PDF viewer. Conditions: (a) the
  File Manager stays Admin-only for upload and view; opening it to others through `fmg.FolderPermissions`
  reopens this item; (b) browsers are managed and current (cost if wrong: a Firefox pdf.js engine bug
  reaches Admins only); (c) keep the extension-based blob retyping to `application/pdf` and the server
  `%PDF-` check. Open question (at).
- **docx-preview renders in a sandboxed frame.** The frame has no `allow-scripts` and a CSP that blocks
  fetches. Re-check both on any docx-preview upgrade: the library builds nodes with the parent document.
  The version is 0.4.1 (Apache-2.0; keep its licence notice).
- **H1, H2, M1 (fixed): the package inspector.** Every policy `.docx` is inspected at upload and at the
  start of every stamp (`PolicyPackageInspector`): a stored package of at most 50 MiB, at most 1,000
  entries, real decompressed bytes counted while streaming (25 MiB per entry, 50 MiB total, declared
  sizes never trusted), XML read with DTDs prohibited and depth at most 128 (also for XML hidden under a
  non-xml name), the main part exactly the Word document type, only hyperlink external relationships, and
  no attached template, alternative-format chunk, OLE, ActiveX or VBA parts. A refusal is 400 at upload
  and 409 at preview and download. The stamper's `MaxCharactersInPart` is 50,000,000 and its SDK failures
  are 409, never 500 (L1).
- **CT-06 R1 (fixed): dangling internal relationship.** The inspector refuses an internal relationship (other than a hyperlink, which the SDK never loads as a part)
  whose target is not an entry, resolved per OPC (from the source part's folder, `/` from the package
  root, `..` normalised, percent-decoded, fragment dropped, case-insensitive). The SDK threw
  `InvalidOperationException` on one: a 500 at preview, now 400 at upload and 409 at preview/download.
- **CT-06 R2 (fixed): duplicate part names.** Two entries whose names are equal ignoring case (with `\`
  read as `/`), such as a second `[content_types].xml`, are refused; before, the stamper returned an
  unstamped copy.
- **CT-06 R3 (fixed): entry count before enumeration.** The inspector reads the count from the End Of
  Central Directory record (zip64 too) and walks the central directory headers in the raw bytes before
  `ZipArchive` builds any entries. More than 1,000, or no EOCD, is refused; the check on the opened
  archive stays as a second line.
- **ISS-012 (fixed, open question (as) answered: strip at stamping): field codes, an allowlist that fails
  closed.** Every stamped copy and preview keeps a Word field (complex or `w:fldSimple`) only when its
  instruction can be judged and its first word is one of: PAGE, NUMPAGES, SECTIONPAGES, SECTION, DATE, TIME,
  CREATEDATE, SAVEDATE, PRINTDATE, TOC, TOA, TC, TA, XE, INDEX, HYPERLINK, REF, PAGEREF, NOTEREF, SEQ,
  STYLEREF, SYMBOL, EQ, FORMTEXT, FORMCHECKBOX, FORMDROPDOWN, MERGEFIELD, AUTHOR, TITLE, SUBJECT, KEYWORDS,
  COMMENTS, LASTSAVEDBY, NUMWORDS, NUMCHARS, FILENAME, DOCPROPERTY, IF, COMPARE, QUOTE, LISTNUM, ADVANCE,
  BARCODE, DISPLAYBARCODE, GOTOBUTTON. Every other field is removed keeping the text it displays: among them
  INCLUDEPICTURE, INCLUDETEXT, INCLUDE, LINK, DDE, DDEAUTO, IMPORT, RD, DATABASE, AUTOTEXT, AUTOTEXTLIST,
  ADDIN, PRIVATE, MACROBUTTON (it runs macros), EMBED, formulas and unknown names (`PolicyFieldSanitizer`,
  before stamping). It covers the body, headers, footers, footnotes, endnotes and comments, and the same under
  the glossary document, and finds field markup by name inside elements the SDK does not know (smart tags) and
  in math runs. The first word skips white space and format characters (U+200B, U+00AD); text between begin
  and separate counts as instruction; tracked changes are judged with and without deleted text (and without
  inserted text unless the field itself was inserted), and every reading must be allowed. A field that cannot
  be judged is removed: other content between begin and separate (`mc:AlternateContent`, a smart tag, content
  control, custom XML, a paragraph, a math run...), a nested field that starts before the name is complete
  (including a name built by a nested QUOTE), a begin, separate or end inside alternate content or deleted
  text, an unknown `w:fldCharType`, a second separate or instruction text inside the result, a field never
  closed. An `mc:AlternateContent` left without any Choice becomes its Fallback's content. The fields that
  stay lose `w:dirty` and their form-field `w:entryMacro` and `w:exitMacro`; `w:updateFields` and
  `w:mailMerge` are removed from the settings wherever they are. Every step is linear, the settings cleanup
  included: each changed parent is rebuilt once (time-bounded tests on 100k paragraphs, 20k fields in one
  paragraph and 200k + 200k settings elements). The stored file is not changed (the upload keeps the
  original).
- **Embedded packages are not inspected inside (accepted residual).** An embedded plain `.xlsx` or `.docx`
  package stays in the copy as uploaded; its own content (for example DDE formulas or external links in an
  embedded workbook) is not inspected. Opening it needs a double-click on the object, and Excel warns before
  updating links or starting DDE. Macro-enabled, OLE and ActiveX embeds are refused by the inspector. The
  inspector does not check image or media parts' content either, only sizes and relationships.
- **M2 (fixed, open question (ar)): Department Lead narrowing.** A caller without all-documents reach sees,
  downloads and copy-signs only employees in their `ScopePolicies.Policy` reach on a multi-department
  document; delete and management signatures need every assignment row in their department (409). It
  follows the employee's CURRENT department.
- **L2 (fixed): captions are XML-safe.** Characters XML cannot hold and unpaired surrogates are dropped
  before stamping.
- **L3 (fixed in the scripts; Ralph runs them): import names.** `Migration/09_FileManager_Import.ps1` skips names with `$(`,
  control or Unicode format characters, reserved characters or over 255 characters; manifest stored names
  are re-validated. Run the generated SQL and `09_FileManager_Import.sql` with `sqlcmd -I -x -f 65001`.
- **App-wide: a unique-constraint violation is 409, not 500.** `UniqueConstraintException` maps to 409;
  the constraint name is logged at Warning; primary-key violations stay 500 (detected by SQL Server's
  English message text, `UniqueViolations`, info I1). EF's own Update-category log still records
  duplicate key ids: pre-existing, ids only.
- **`HasAnyPermission` exists and is used only on policy preview and download** (a manager with
  `policy.view` or an assignee with `policy.acknowledge`; the service then decides which copy, or 404).
- **L4 reflection test.** `PolicyService` is a permitted `IFileReader` consumer (with
  `RecordFileReader`, `PolicyDocumentService` and `FileManagerFileService`): it reads back only the file
  its own save returned, to run the inspector.
- **Restore and purge can race** on one Trash item (Admin only, no tokens): accepted.
- **Oversized File Manager uploads answer a bare 413.** The limit is 53,000,000 bytes; IIS's default
  `maxAllowedContentLength` (30,000,000) already needs Coaching's 70,000,000 precondition.
- **HR under D2 has no Policies reach.** An HR-only caller gets 403 until open question (d); open
  question (am) covers HR employees in required sets.

---

## Plan 07 residuals (final review, 2026-12-03)

OVR (`ovr`). Accepted, pending Ralph.

- **L1 (Low, accepted, open question (ak)): a Supervisor signature stays after a later edit.** Edits
  lock only on the employee signature (ruling R10), so an edit by Admin, OM or BPM leaves the
  Supervisor signature on the changed report. Same as PIP L2; (ak) now covers OVR too. Options: drop
  the Supervisor signature on an edit by someone else, or refuse edits once a Supervisor signature
  exists except by the signer.
- **L2 (Low, accepted): the team-lead picker lists names across departments.** `GET
  dropdowns/team-leads` (`ovr.create`) lists all active operations staff titled "Team Lead" or
  "Manager", including senior staff otherwise hidden under BR-ACC-003. Names only, no record access;
  accepted on the precedent of PIP's manager picker.

---

## Plan 08 (SFR3) residuals (final review and security audit, 2026-12-15)

SFR3 Analytics (`sfr3`). Fixed in the final fix wave: the Notes KPI overflow that made the dashboard
answer 500 (values capped below 1e12, overflow-safe rounding), quadratic Notes and tier patterns,
formula calculation on import (stored results only), a 50 MB unpacked budget, a 100,000-row cap, one
import at a time (409), a 2,000-character Notes cap, a 1,000-issue cap on `ErrorsJson`, the self-link
(409) and `.csv` on the Sfr3Import purpose. Accepted, pending Ralph:

- **L2 (Low, accepted, ruling R26): search terms travel in the query string.** The two data lists and
  the import history take `search` (names, teams, file names) as a GET parameter, so it is written to
  the IIS request log. Same as every other DataTable in CoreTrack; no record content beyond what the
  caller typed.
- **Perf watch: the dashboard loads every current row per request.** `GET /api/sfr3/dashboard` reads
  all `IsCurrent = 1` rows of both tables (no projection, no cache) and re-parses every Note. Bounded
  now (Notes 2,000 characters, linear patterns), but it grows with history. Measure on dev (row
  counts, JSON size, response time) before release; a cache or a period window is the next step.
- **Link race (accepted, ruling R26): last write wins.** Two Admin, OM or BPM users linking the same
  unmatched row at the same moment both pass the "still unmatched" check and the later save wins. The
  generic repository has no conditional update, so the re-check is not trivial; the window is
  milliseconds and both links are deliberate.
- **The one-import gate is per process.** `Sfr3ImportGate` is a singleton; with a web garden or a
  farm each worker has its own gate, so the bound is per worker.
- **Dependency audit not run.** `dotnet list package --vulnerable` and `npm audit` need network
  access and were not run in this wave (ClosedXML 0.105.0 and its packaging dependencies included).
  Run both before release.

---

## Plan 09 (EVR) residuals (final review and security audit, 2026-12-17)

Trainee Attendance (`evr`). Fixed in the final fix wave:

- **M1: a chosen head outside the trainee's reach** (ruling R37). Send refuses (409) a head who is neither
  the default head nor someone whose own access reaches the trainee under `ScopePolicies.Evr`; the head
  search marks them with `canBeHead = false`. Stand-in, open question (cc).
- **M2: unbounded Cc parsing and request bodies** (ruling R38). Cc is refused above 50 raw entries before
  any entry is read, de-duplicated with a case-insensitive set, each address at most 254 characters, and
  parsed once in the validator. Every EVR POST and PUT carries `[RequestSizeLimit(1_000_000)]`
  (`EvrReportsController.WriteRequestLimit`; a signature is at most 500 KB), on the PIP acknowledge
  precedent; a test pins it on all 30 actions.
- **L2: the subject saw their own unissued EVRs** (ruling R39). A caller who reaches others sees an EVR
  about themselves only when Issued or Signed, without notes, override reason, cancel reason, Cc or
  history, and never their own enrolment (`EvrSelfView`, one helper for every read).
- **L3: a head signature could survive a concurrent void, revert or cancel** (ruling R40). Head sign and
  void both update the report row, so its RowVersion makes the later save answer 409; Send also clears
  any Head or Trainee signature not tied to an Active request, history row first.
- **L4: Level 4 alert logs carried the exception.** They now log the exception type and SMTP status only.
- **L5: detection run errors stored exception text** in `DetectionRuns.ErrorsJson`. They now store a
  fixed message per enrolment (or per run); the detail goes to the server log.
- **L6: the signing e-mail preheader carried the subject line** unencoded. It is now a constant.
- **L8: override text goes on the memo without warning** (ruling R41). The Override dialog now says the
  sanction override, policy basis override and reason print on the memo the trainee and head see.

Accepted or deferred, pending Ralph (ruling R42):

- **I1 (Info, accepted): the sign page answers 403 to a caller who reaches the EVR but is not its
  signer.** "You are not the signer for this EVR." reveals nothing the caller cannot already see
  through `evr.view`; a caller outside scope still gets 404.
- **I2 (Info, accepted): rule sets are readable with `evr.view`.** They are policy data (levels,
  thresholds, sanctions), the same for every trainee, with no personal data.
- **L1 (Low, deferred, open question (cd), ISS-026): Cc accepts any external address.** Up to 10
  well-formed addresses are accepted, inside or outside the company, and the Signed notice goes to the
  same list. A domain allow-list is a decision first.
- **L7 (Low, deferred, ISS-027): roster writes keep no history.** Trainee Attendance is the first in-app
  writer of `app.EmployeeRosters`, which decides team reach in every module, and a change records no
  before and after values. A history table is a schema change, so it needs its own plan.

---

## Verified clean

The same review checked these and found no issue. Recorded so the work is not
repeated:

- **Dynamic-LINQ injection is genuinely closed** — the search term binds as a
  `ConstantExpression`, and sort columns resolve against a server-owned
  allow-list rather than client input.
- No raw SQL anywhere.
- JWT validation is complete, with nothing left defaulted open.
- `CurrentUser` fails closed on every claim shape.
- No user-impersonation surface. Admin role previews (ADR 0007) only NARROW the Admin's own access
  (effective types, permissions, menus, record scope) and never switch identity: `UserId`, the
  EmployeeId, audit stamps and "own" checks stay the Admin's (ADR 0010).
- Error responses leak nothing — the unhandled branch returns only a trace id.
- Logging is not a secret sink.
- No secrets committed.
- CORS is environment-split and denies by default.
- Paging is bounded.
- Mass assignment is closed on write paths.

---

## If you act on one thing

The High finding and the two `is_active`/`is_lock_out` gaps are the same problem
wearing three hats: **this system trusts a token and never re-checks the account
behind it.** One handler consulting `user_access`, `is_active`, and `is_lock_out`
closes all three. The cost is a database round-trip per request, which is exactly
the tradeoff worth deciding deliberately rather than by default.
