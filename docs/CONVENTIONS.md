# Conventions

These are the rules this template's code follows, taken from the System
Configuration slice (`SystemMenus`, `UserAccesses`, `UserAccessTypes` in
`src/CAS.CoreTrack.Application/Features/`), the reference slice now that the template's sample
modules are gone (design D7). A later
plan's code generator is written against this document — the rules stated here become
the rules every generated module follows. Each rule is stated with the reason it
exists, because a rule without its reason is the first thing the next developer
discards when it becomes inconvenient.

## Controllers contain no `try`/`catch`

`ExceptionHandlingMiddleware` (`src/CAS.CoreTrack.Web.Server/Middleware/ExceptionHandlingMiddleware.cs`)
is the single place an exception is turned into an HTTP status and an `ApiResponse`
envelope. If a controller caught its own exceptions it would either duplicate that
mapping or produce a response shaped differently from every other endpoint. Throw
`NotFoundException`, `ValidationException`, `ForbiddenException`, or `ConflictException`
from `Application` and let the middleware do the rest; anything else falls through to
the generic 500 branch, which logs the full exception (with stack trace) and returns
only a trace-id reference to the caller — never the exception's own message.

## Services return `ApiResponse` / `ApiResponse<T>`; controllers never build envelopes

Every method on `ISystemMenuService` / `IUserAccessTypeService` / `IUserAccessService` returns `ApiResponse` or
`ApiResponse<T>` (see `Common/Models/ApiResponse.cs`), built with `ApiResponses.Ok(...)`.
Controller actions just `return Ok(await service.XAsync(...))`. If controllers built
their own envelopes, two endpoints could disagree on the shape of "success", and the
client's shared response-unwrapping code would need per-endpoint special cases.

## `Application` never references Entity Framework; materialise via `IQueryExecutor`

`Application` has a project reference to `Domain` only — no EF Core package reference.
Services build `IQueryable<T>` against `IGenericRepository<T>.Query()` and pass it to
`IQueryExecutor.ToListAsync` / `CountAsync` / `FirstOrDefaultAsync`
(`Common/Interfaces/IQueryExecutor.cs`) to run it. This is what keeps `Application`
swappable in principle and, more immediately, what keeps a later "Application" test
project free of a database dependency: the interface can be faked without EF ever
being referenced from that layer.

## Timestamps come from `IDateTimeProvider`; audit fields are stamped by the interceptor

`IDateTimeProvider.Now` (`Common/Interfaces/IDateTimeProvider.cs`) returns Asia/Manila
wall-clock time — every timestamp a user reads must come from here, never from
`DateTime.Now` or `DateTime.UtcNow` called directly, so all of them agree on the same
clock and the same timezone. `CreatedAt`/`CreatedBy`/`UpdatedAt`/`UpdatedBy` are never
assigned by a service — `AuditableEntityInterceptor`
(`src/CAS.CoreTrack.Infrastructure/Persistence/Interceptors/AuditableEntityInterceptor.cs`)
stamps every tracked `IAuditableRecord` (INT user ids) in `SavingChanges`/`SavingChangesAsync`, and throws a `ConflictException` when a NOT NULL `CreatedBy` has no signed-in user. On an update it
also keeps `CreatedBy` and `CreatedAt` as stored, on every table that has them (even through
`Repository.Update`, which marks every property modified), because "own" (BR-SIG-002) compares
`CreatedBy` with the caller. Look at
`SystemMenuService.CreateAsync` (`Features/SystemMenus/SystemMenuService.cs`): it never sets `CreatedAt`, yet the row it returns has one.
If a service stamped these fields itself, an update path that forgets to touch
`UpdatedAt` would silently keep a stale value — the interceptor makes that omission
impossible because it runs on every save, not on every code path a developer remembered
to write.

## A new entity gets no repository class — use `unitOfWork.Repository<T>()`

`IUnitOfWork.Repository<T>()` (`Common/Interfaces/IUnitOfWork.cs`) returns a generic
`IGenericRepository<T>` backed by `GenericRepository<T>`
(`src/CAS.CoreTrack.Infrastructure/Persistence/Repositories/GenericRepository.cs`),
with `GetByIdAsync`, `GetTrackedAsync`, `GetAllAsync`, `FindAsync`, `ExistsAsync`, `Query()`, `AddAsync`,
`Update`, `Remove`. `GetByIdAsync` is tracked but loads no navigation; `Query()`, `FindAsync` and
`GetAllAsync` are untracked; there is no lazy loading. When a service changes an entity together
with its children, load it with `GetTrackedAsync(where, ct, e => e.Children)` (the `Include` is
applied in Infrastructure, so `Application` stays EF-free). `SystemMenuService`, `UserAccessTypeService` and `UserAccessService` use only this surface
for `SystemMenu`, `UserAccessType` and `UserAccess` — none has a dedicated repository class. Writing a new
`IFooRepository`/`FooRepository` pair for every entity is exactly the kind of
boilerplate a template exists to eliminate, and it multiplies the number of places a
future bug can hide. Add a typed repository — the way `IUserAccessRepository` /
`UserAccessRepository` exists for the menu-tree and permission queries a generic
`IQueryable<T>` cannot express in one round trip — only when the generic surface
genuinely cannot express the query, and say why in a comment at the point you add it.

## `IUnitOfWork` is not `IAsyncDisposable`

`IUnitOfWork` (`Common/Interfaces/IUnitOfWork.cs`) has no `Dispose`/`DisposeAsync`
member, and `UnitOfWork`
(`src/CAS.CoreTrack.Infrastructure/Persistence/UnitOfWork/UnitOfWork.cs`) does not
implement one either. The scoped `CurrentApplicationDbContext` it wraps is owned by the
DI container, registered with `AddDbContext` in
`src/CAS.CoreTrack.Infrastructure/DependencyInjection.cs`, and the container
disposes it at the end of the request scope. If `UnitOfWork` also disposed the context
it was constructor-injected with, a second consumer resolved in the same scope — or the
container's own end-of-scope disposal — would dispose it a second time. Do not add
`IDisposable`/`IAsyncDisposable` to `IUnitOfWork`; let the container own that lifetime
exclusively.

`IUnitOfWork.DiscardChanges()` (`ChangeTracker.Clear()`) drops every pending change and detaches every loaded
entity. Use it only for per-item isolation in a batch loop that saves item by item (EVR detection, one save per
trainee), so a refused item's changes are not sent again with the next item; reload anything you still need after
it. Never call it inside `ExecuteInTransactionAsync`.

## DataTable sortable and searchable column names live in the service's `DataTableOptions`, never in the request

`DataTableRequest` (`Common/Models/DataTable.cs`) is client-supplied and every value on
it is untrusted; `DataTableOptions.SortableColumns`/`SearchableColumns` is server-owned
and defined once per service — see `SystemMenuService.TableOptions`
(`Features/SystemMenus/SystemMenuService.cs`). `QueryableExtensions.ApplySort`/`ApplySearch`
(`Common/Extensions/QueryableExtensions.cs`) build `System.Linq.Dynamic.Core`
expressions from these column names. If a column name reached Dynamic LINQ straight
from the request body, a client could supply an arbitrary expression
(`"Name.Substring(0,1) + \"x\""`, or worse) instead of a column — `ApplySort` guards
against this by falling back to `DefaultSortColumn` whenever the requested
`SortColumn` is not in the server's own `SortableColumns` list, so an unrecognised or
malicious value is silently ignored rather than evaluated. Note which string it then
passes on: `ApplySort` hands Dynamic LINQ the *matched entry from `SortableColumns`*,
not the request's own text, so even a value that matches case-insensitively contributes
no client-authored bytes to the parsed expression.

## `DataTableOptions.SearchableColumns` may name string columns only

`ApplySearch` (`Common/Extensions/QueryableExtensions.cs`) emits
`{col} != null and {col}.Contains(@0)` for each searchable column, deliberately without
a `.ToString()` call, because EF Core can throw at query-translation time — not at
compile time — when a conversion call is added ahead of `.Contains` on a non-string
member. `SortableColumns` has no such restriction, because `OrderBy` translates
non-string members without trouble; only `SearchableColumns` is limited to string
columns. Putting a numeric or enum column (a price, a status) in `SearchableColumns`
compiles cleanly and then fails the first time a caller actually searches — always
verify a searchable column's CLR type is `string` before adding it.

## Permissions are `<module>.<action>`; the same string appears in two places

`[HasPermission("systemsettings.view")]` on the controller action
(`src/CAS.CoreTrack.Web.Server/Authorization/HasPermissionAttribute.cs`,
used in `Controllers/SystemMenusController.cs`, `Controllers/UserAccessController.cs` and
`Controllers/UserAccessTypesController.cs`) and
the client's `<Can permission="systemsettings.create">` gate use the exact same string — those
two, and nowhere else. `HasPermission` throws `ForbiddenException` when
`ICurrentUser.HasPermission` returns false, which the exception middleware turns into
403. If the two spellings drifted — say `systemsettings.view` on the server and
`systemsetting.view` on the client — the UI element would render (the client's own copy of
the permission list would say it can) but every call it makes would 403, which is a much
harder bug to notice than an element that simply does not render.

Permissions live in **this** application's database (the `CoreTrack` connection), not in
the token, in the `app` schema (ADR 0005). `app.Permissions` lists every code the
application recognises, `app.UserAccessTypePermissions` grants a code to an access type
(`app.UserAccessTypes`), and a user inherits grants through their `app.UserAccess` rows.
`src/CAS.CoreTrack.Infrastructure/Identity/CurrentUser.cs` resolves the effective access
types and the permissions once per request, all rows `IsActive`; nothing is cached across
requests. The token proves *who* the caller is via `user_id`; it does not say what they may
do, so a grant or revocation takes effect on the next request. Adding a permission is a row
in `app.Permissions` plus a grant (the seeded catalog is in
`references/database/Sql/App_Schema.sql`).

## Create and update return the DTO by re-reading through the projection only when it carries a joined field

`SystemMenuService.CreateAsync`/`UpdateAsync` return `await GetByIdAsync(id, ct)`, a second
round trip through the `ProjectedQuery()` projection. `SystemMenuDto` carries `ParentMenuName`
(a joined value) and the granted access types (rows of another table), and `Adapt` can only
copy what the tracked `SystemMenu` already holds — those were never loaded, so `Adapt` would
return a menu whose `parentMenuName` and access types are empty on every create and update.
A DTO carrying nothing from another table could `Adapt` the tracked entity and skip the
second query. Rule: **re-read
through the projection when the DTO carries a field from a joined table; `Adapt` the
tracked entity otherwise.**

## CoreTrack modules return available rows only (ADR 0002)

Every CoreTrack module follows ADR 0002: `IsDeleted` and `IsActive` both mean "available on the
frontend". Lists, tables, dropdowns and detail endpoints return available rows only
(`!e.IsDeleted` and/or `e.IsActive`, whichever columns the table has); delete makes a row
unavailable (`IsDeleted = 1` on records, `IsActive = 0` on lookups) and never issues a `DELETE`;
uniqueness guards and unique indexes are scoped to available rows in both halves (the service
check and the `.HasFilter(...)` in the SQL script and the EF configuration), so a removed name
can be reused. Scope only one half and they disagree: an unfiltered index turns a re-created name
into a 500 from SQL Server, and an unfiltered guard turns it into a 409 for a row the user cannot
see. The two sections below are the System Configuration exception, not the module rule.

## System Configuration only: list endpoints return every row; dropdowns return active rows

ADR 0002's dated exception. The access screens (`SystemMenuService`, `UserAccessTypeService`,
`UserAccessService`) manage availability itself, so their lists keep the template behaviour:
`SystemMenuService.GetAllAsync` and its table query have no `IsActive` filter, while
`SystemMenuService.GetDropDownAsync` has `.Where(m => m.IsActive)`. An Admin who cannot see a
revoked grant or a hidden menu cannot restore it; a picker for something being created *now* must
not offer a retired parent. Rule (System Configuration only): **lists show inactive rows with a
badge; dropdowns return active rows only.**

## System Configuration only: soft delete deactivates, and a deactivated row is reactivated by edit

`DeleteAsync` on the System Configuration services sets `IsActive = false` and issues no `DELETE`:
the rows are referenced by other tables and by history. Name guards are scoped to active rows
(`UserAccessTypeService` checks `t.AccessTypeName == name && t.IsActive && t.UserAccessTypeId != exceptId`).
Several unique constraints on these tables are NOT filtered on `IsActive`
(`UQ_UserAccess_User_Type`, `UQ_UserAccessTypes_AccessTypeCode` — a code is never reusable —,
`UQ_UserAccessTypeMenus_Type_Menu`), so a deactivated grant is **reactivated by editing it**
(`UserAccessService.UpdateAsync`; `CreateAsync` answers 409 "reactivate that grant instead"), and a
menu's removed access-type grant is reactivated when the menu is saved. Whether to filter those
constraints is an open schema item (ADR 0002 amendment). Outside System Configuration, do not
reactivate rows by edit: follow ADR 0002.

## A create or update naming a missing or inactive foreign key answers 409, not 400

`SystemMenuService.EnsureAccessTypesActiveAsync` and `EnsureParentIsActiveAsync` throw
`ConflictException` — 409 — when a requested access type or parent menu matches no active
row, and the FluentValidation rules in `Features/SystemMenus/SystemMenuValidators.cs` never
touch it. The split is by *what went wrong*, not by
convenience: FluentValidation owns malformed input (a missing name, an over-long path)
and answers 400, because the request itself is unusable. A well-formed request naming an
access type that does not exist or has been deactivated is a conflict with the current
state of the referenced set — the same request would have succeeded yesterday and may
succeed again tomorrow — which is what 409 means. Rule: **referential guards throw
`ConflictException`; validators never query the database.**

## There is no settings table and no audit-trail table (yet)

The template shipped `SystemSetting` and `AuditLog` entities over `dbo.system_settings` and
`dbo.audit_logs`. Neither table is deployed in `[cas.coretrack]`, nothing read or wrote them, and
CoreTrack removed both mappings (2026-11-24). The template's shapes stay in
`references/template/db/seed/001_template_tables.sql` for reference only.

- **Settings:** a `SystemSettings` table is added in the System Settings phase, under CoreTrack's
  naming (PascalCase, a module schema, `<Table>Id` key — ADR 0003), not as `dbo.system_settings`.
- **Audit trail:** `AuditableEntityInterceptor` stamps `CreatedAt`/`CreatedBy`/`UpdatedAt`/`UpdatedBy`
  on each row, which is not an audit trail. A module that needs history writes its own (e.g.
  `fmg.ActivityLog`, `evr.Histories`).

## Table and column names are spelled as in the schema files and set only in `IEntityTypeConfiguration<T>`

CoreTrack schemas are PascalCase (`app.UserAccessTypes.AccessTypeName`, ADR 0003). Some deployed
views are not: `app.CombinedUserInformationView`, `app.TraineeEmployeeView` and
`app.ShiftAttendanceLogsView` alias snake_case columns. Either way the name is copied from what is
deployed, `references/database/Current/` (ADR 0008), never inferred.

Every table, e.g. `builder.ToTable("UserAccessTypes", "app")`, and every column, e.g.
`builder.Property(e => e.AccessTypeName).HasColumnName("AccessTypeName")`
(`src/CAS.CoreTrack.Infrastructure/Persistence/Configurations/CurrentApplication/Tables/App/UserAccessTypeConfiguration.cs`,
`SystemMenuConfiguration.cs`), is named in its own `IEntityTypeConfiguration<T>` class, never
inferred from the C# property name and never overridden with a `[Column]` /
`[Table]` data annotation on the entity itself. Entities in
`src/CAS.CoreTrack.Domain/Entities/` stay Pascal-case C# with zero persistence
attributes, so `Domain` keeps its zero-package-reference rule (no
`Microsoft.EntityFrameworkCore` attribute types leaking into it) and every mapping
decision lives in exactly one file per entity, in `Infrastructure`, where a schema
review can find all of it at once.

## Migrations are design-time only, and go through `CurrentApplicationDbContextFactory`

`references/database/` is the source of truth for the deployed schema (ADR 0001). EF Core migrations exist for local development only, and they
cannot use the app's own startup path: `AddInfrastructure` resolves the
CurrentApplication connection string out of the super application's `database_connections`
table before the host is built, so every `dotnet ef` command would otherwise need a
reachable super application database and a decryptable key row just to scaffold a file.
`CurrentApplicationDbContextFactory`
(`src/CAS.CoreTrack.Infrastructure/Persistence/DbContexts/CurrentApplicationDbContextFactory.cs`)
is an `IDesignTimeDbContextFactory<CurrentApplicationDbContext>` that reads a plain
connection string from the `CAS_DESIGN_TIME_CONNECTION` environment variable and throws a
message naming that variable when it is absent. It is used by tooling only — runtime
startup is untouched and still fails fast without its database.

```powershell
$env:CAS_DESIGN_TIME_CONNECTION = "Server=...;Database=...;TrustServerCertificate=True"
dotnet ef migrations add <Name> `
  --project src/CAS.CoreTrack.Infrastructure `
  --startup-project src/CAS.CoreTrack.Infrastructure `
  --context CurrentApplicationDbContext
```

`--context` is required because this assembly holds two `DbContext`s.

## Access control reads the `app` schema

Every `[HasPermission]` request runs the `app.UserAccess` -> `UserAccessTypes` ->
`UserAccessTypePermissions` -> `Permissions` join through `CurrentUser` (ADR 0005), so
deactivating a grant, an access type or a permission revokes access on the next call.
Two gaps remain: an employee login with no active grant falls back to Agent ("no row =
Agent"), and the login's `is_active`/`is_lock_out` are not part of the grant query, so an
inactive login with active grants keeps its permissions. System Configuration is gated by
`systemsettings.view/create/edit/delete`.

There is one source for "which access types is this request acting as": `CurrentUser`. Permissions,
menus and record scope all derive from it, which is how an Admin role preview (ADR 0007) narrows
them all at once. Read access types only through `ICurrentUser.GetAccessTypeCodesAsync`; never
from a claim or by querying `app.UserAccess` directly.

See `docs/SECURITY-NOTES.md` for the open findings and
`docs/adr/0005-access-control-uses-the-app-schema.md`.

## Employee-record modules use the shared scope, lifecycle and file reader

Any module whose rows are about an employee (Scorecard, PEV, Coaching, PIP, OVR, ...) gets its
access rules from `IRecordScope`, `IRecordLifecycle` and `IRecordFileReader`, never from its own
checks (ADR 0006). They answer 404 for a record the caller cannot see, identical to a missing id,
and 409 for a rule broken on a visible record.

**Record scope** (`Application/Common/Access/IRecordScope.cs`):

- Project the row with its scope fields (`IScopedRecord`: subject employee id, `CreatedBy`, snapshot
  department id, signed-by-employee flag) and pass the result straight in, null included. Do not throw
  your own `NotFoundException` for a scoped entity.
- Lists and tables: `await scope.ApplyAsync(repo.Query().Where(e => !e.IsDeleted), ScopePolicies.EmployeeRecord, e => e.EmployeeId)`
  BEFORE paging, so counts never include hidden rows. Single-record lookups filter the same way
  (`.Where(e => e.Id == id && !e.IsDeleted)`, ADR 0002), so a deleted record is the same 404 as a missing one.
- Create: call `EnsureCanCreateAboutAsync` BEFORE any FK or existence check on the employee, or the
  "employee missing" 409 tells the caller which ids exist.
- Edit and delete: `EnsureCanEditAsync` / `EnsureCanDeleteAsync`. The subject comments on and signs
  their own record through `EnsureCanSignAsync` with `SignerRole.Employee`, never through edit.
- Caller access types come only from `ICurrentUser.GetAccessTypeCodesAsync`, so an Admin preview
  (ADR 0007) narrows scope with no extra code. New policies must keep ADMIN's reach at least as wide
  as AGENT's and HR_PERSONNEL's (a test enforces it).

**Signatures** (`Application/Common/Records/RecordLifecycle.cs`):

- The entity implements `ISignedRecord<TSignature>`; its signature entity implements `ISignature`
  (map `IsDeleted` if the table has the column).
- **Load the record tracked with its Signatures via `GetTrackedAsync`**:
  `await repo.GetTrackedAsync(r => r.RecordId == id, ct, r => r.Signatures)`. `GetByIdAsync` leaves
  `Signatures` empty and `Query()`/`FindAsync` are untracked, so with either one the duplicate-role
  check passes vacuously and an `AllOf` rule never completes. Pass the result straight in, null
  included.
- Declare the module's roles once, in code, as a `SignatureRoles` (`new("Employee", "Supervisor")`;
  spell them as the module's CHECK constraint stores them, e.g. lowercase for Scorecard). The role a
  call passes must be one of them (anything else is an `ArgumentException`, a programmer error) and
  never comes from the request body. Roles are compared case-insensitively everywhere in the
  lifecycle, because migrated rows use both spellings; the declared spelling is stored.
- `AddSignatureAsync` does the scope check, the signed lock (a Completed record answers 409), the
  signer check (the signer is the session's employee) and the duplicate-role check (BR-SIG-006), then
  stamps `SignedAt` from `IDateTimeProvider`. `Complete(record, rule)` sets Completed only when every
  role in the `CompletionRule` has signed. Neither saves: call `AddSignatureAsync`, then `Complete`,
  then the ONE `SaveChanges`, so the signature and the status commit together.
- Signature image format (D5): a PNG data URL, `data:image/png;base64,...`, at most 500,000
  characters and at most 2000 x 1000 px, read from the PNG header without decoding pixels
  (`SignatureImage`; the client mirrors the caps in `signatureLimits.ts`). A bad image is a 400.
- Saved signatures are served by `api/saved-signatures` (max 3 active per employee).

**Files** (`Application/Common/Files/`):

- A record-owned file is downloaded only through `IRecordFileReader.OpenForRecordAsync`: load the
  parent record with its stored-file column, pass it with a selector such as `r => r.StoredFileName`,
  and the scope check runs before the disk is touched. Never inject `IFileReader`, and never call a
  store read for a record-owned file. A reflection test over `Application`, `Infrastructure` and
  `Web.Server` allows only `RecordFileReader` and the three Plan 06 services that read a file that is
  not an `IScopedRecord` (`PolicyDocumentService`, `PolicyService` for its own just-stored upload,
  `FileManagerFileService`) to take `IFileReader` (constructor or method parameter).
  The store (`LocalFileStore`) and the reader (`LocalFileReader`) are separate classes registered by
  interface only, so an `IFileStore` cannot be cast to an `IFileReader`.
- Uploads go through `IFileStore.SaveAsync` with a `FilePurpose` (extension allow-list, size limit,
  magic-byte check). Upload endpoints carry `[RequestSizeLimit]` and `[RequestFormLimits]`.
  If the database save fails after an upload, call `PurgeAsync`.
- Download responses send `Content-Disposition: attachment` and `X-Content-Type-Options: nosniff`.

## Unique-key races answer 409; two-permission actions use `[HasAnyPermission]`

- A unique-constraint violation is mapped app-wide to 409 (`UniqueConstraintException`, constraint name
  logged at Warning; primary-key violations stay 500). To give a rule's own text, catch it with
  `catch (UniqueConstraintException race) when (race.Is(<constraint name>))` and throw the 409 yourself.
- `[HasAnyPermission(a, b)]` opens an action to a holder of either permission; the service must then decide
  what each may see. It is used only on Policies preview and download.

## Generated modules

`node tools/generate-module.mjs <Entity>` is the default way to add a module — not a
convenience alongside hand-copying the System Configuration slice, but the intended path. It
writes files derived from `tools/templates/`, which is the source of truth for a
module's shape: every rule stated in this document, on both the backend and the
client, is encoded there as a template, not just as prose here.

That has a direct consequence for anyone changing a convention rather than following
one. **A change to a convention means changing the templates too**, and
`npm run verify:templates` (`tools/verify-templates.mjs`) is what catches the
omission: it generates a probe module from the current templates, in both shapes,
and builds and type-checks it against today's shared machinery. Change
`createCrudApi`'s signature, rename `IQueryExecutor`, or add a rule to this document
without touching the matching template, and this is the check that fails — loudly,
before a real project generates a module from a template that quietly no longer
matches what this file says. See `docs/ADDING-A-MODULE.md` for the full walkthrough.

The templates deliberately generate only `Name`, `Description`, and `IsActive`. A
generator that guessed at an entity's real fields would produce code the developer
has to delete rather than code the developer keeps — there is no reasonable
inference from an entity name like `Invoice` to the fields it actually needs.
`docs/ADDING-A-MODULE.md`'s "Adding a field" section states the order additional
fields are added in by hand, and why that order.

## Client conventions

These rules govern `src/cas.coretrack.web.client/`, taken from the
`system-configuration` feature in `src/cas.coretrack.web.client/src/features/`. As with the backend rules above, a
later plan's code generator is written against this section — the rules stated here
become the rules every generated client module follows.

### Features reach the API only through `createCrudApi` + `createCrudQueries`

`createCrudApi` (`src/shared/api/crudFactory.ts`) turns one resource name into a typed
`getAll`/`getById`/`getDropDown`/`getTable`/`create`/`update`/`remove` surface;
`createCrudQueries` (`src/shared/api/queryFactory.ts`) wraps that surface in TanStack
Query hooks whose mutations already invalidate the resource's whole key space on
success. A feature's `api.ts` and `queries.ts` are each one function call — see
`src/features/system-configuration/api.ts` and `queries.ts`. A hand-written `axios` call in a
feature bypasses that invalidation wiring: a create would resolve successfully but
leave the on-screen list stale, because nothing told TanStack Query the cached list
query is now out of date.

### No component reads `res.data.data`

`request<T>` (`src/shared/api/httpClient.ts`) is the single interceptor that unwraps
the server's `ApiResponse<T>` envelope and returns `T` — callers get the payload
directly, never the envelope. A component or hook that unwraps a second time (`res.data
.data`, or checking `.isSuccess` itself) has coupled itself to the envelope's shape;
if that shape changes, every place that duplicated the unwrapping needs to change with
it, instead of the one interceptor.

### A list page is composition, not logic

A generated `<Entity>Page.tsx` is `PageHeader` + `DataTable` + a form
dialog + `ConfirmDialog`, wired together with a couple of `useState`/`useDisclosure`
calls — nothing else — and is held to a target of **100 lines or fewer**. The one
hand-built slice, `src/features/system-configuration/pages/SystemConfigurationPage.tsx`,
composes three such tables as tabs and is longer (about 240 lines) for that reason; the
target still applies to a single-table page. Logic that would push a page past that — a derived
filter, a multi-step confirmation, anything beyond wiring — belongs in the feature's
`components/` or a hook, not inline in the page. A page that accretes logic stops being
the thing a developer can read top-to-bottom to understand what the screen does.

### Permission strings are duplicated deliberately

`[HasPermission("systemsettings.view")]` on the server and `<Can permission="systemsettings.view">`
/ `PermissionGuard` on the client spell the identical string, in exactly two places —
see this file's backend section, "Permissions are `<module>.<action>`". They must never
drift: `<Can>` decides whether an element renders using the permission list the server
sent in the `verify_token` payload, and the server decides whether the call it makes
succeeds by resolving the same strings from its tables. If the two spellings disagree, the UI element still renders
(the client's check passes) but every call it makes 403s — a far harder bug to notice
than an element that simply never appears, because nothing on screen suggests the
button is wired to a permission at all.

### Server-side tables pass `sortKeyFor`

`SystemConfigurationPage.tsx` passes `<DataTable sortKeyFor={(columnId) => SYSTEM_MENU_SORT_KEYS[columnId]}
.../>`, mapping each table column id to the server's `SortableColumns` entry
(`SYSTEM_MENU_SORT_KEYS` in `src/features/system-configuration/components/columns.tsx`). A column absent from
that map is unsortable by design: `QueryableExtensions.ApplySort` on the server rejects
any `sortColumn` not in its own `SortableColumns` list and falls back to
`DefaultSortColumn` silently (see this file's "DataTable sortable and searchable column
names" rule) — so a client that let a user click a column not in the map would produce
a sort request that quietly does nothing, with no error to explain why. A default-shape generated page
skips `sortKeyFor` because it fetches the full list client-side and never sends a sort
request to the server at all.

### Client validation mirrors the server's validators and is never trusted

`systemMenuSchema` / `userAccessTypeSchema` (`src/features/system-configuration/schema.ts`)
are `yup` schemas that restate the same rules as `CreateSystemMenuRequestValidator` /
`CreateUserAccessTypeRequestValidator` on the server — same required fields, same length limits,
same numeric bounds. The server validates every request regardless of what the client
checked; `yup` exists only to give a user immediate feedback without a round trip. When
the server rejects a request anyway (a 400 with field-keyed errors, or a race the
client-side check could not see), the dialogs hand the error to `applyServerErrors`
(`src/shared/lib/applyServerErrors.ts`), which maps each server error back onto the
matching form field via `form.setError` and toasts anything that does not map to a
field the form has. That helper is shared rather than copied per feature for the same
reason `FormDialog` is: it is the single place the PascalCase-to-camelCase bridge and
the unmapped-key fallback are decided, so a new module cannot get either subtly wrong
by re-deriving them. A dialog's whole error path is one call plus a fallback toast.
Never treat a passing client-side schema as a reason to skip handling that 400 path.

### The soft-delete indicator matches what the server returns

`system-configuration/components/columns.tsx` carries an `isActive` Active/Inactive badge
(`statusColumn`), and the `ConfirmDialog`s say the row will be *deactivated and hidden from pickers* rather
than that it disappears. In System Configuration (ADR 0002's exception) soft delete sets
`IsActive = false` and lists return every row, so after a "delete" the row is still there: without
the badge the operation looks like a no-op, and copy promising the row will vanish would lie about
what the server does. Every other CoreTrack module returns available rows only (ADR 0002), so its
rows do disappear, and its confirm dialog says the item will be removed and no longer available
(not "deactivated for reactivation"). Rule: **say what the server does: "deactivate" plus a badge
on the System Configuration screens, "remove" everywhere else.**

### Mocks are development-only

`src/main.tsx`'s `enableMocking` starts the MSW worker only when `import.meta.env.DEV
&& import.meta.env.VITE_ENABLE_MOCKS === "true"`. `import.meta.env.DEV` is `false` in a
production build regardless of what `VITE_ENABLE_MOCKS` is set to, so a production
build cannot ship a fake API even if that env var leaks into it. The mocked run is
useful for developing UI in isolation, but it verifies composition and wiring only —
never the real contract; only `docs/RUNTIME-ACCEPTANCE.md`'s "Client" section, run
against the real .NET API, verifies the contract itself.

`VITE_MOCK_ROLE=readonly` swaps the seeded fixture token for one carrying
`systemsettings.view` only, so `<Can>`'s fallback and `PermissionGuard`'s message branch
actually render under mocks; see the client README's "Mock permission roles".

**Where the mocks are more permissive than the server.** `src/mocks/handlers.ts` gets
every *shape* right — the `ApiResponse` envelope, the `DataTableResponse` counts, the
field-keyed 400 — but three error branches the server does enforce are unreachable
under it, so a mocked run cannot prove the client handles them. Since the template's
sample modules were removed, `src/mocks/handlers.ts` mocks only the authentication and
saved-signature endpoints, so System Configuration under mocks has no API behind it at all and
these branches (e.g. the 409s `SystemMenuService` throws for an inactive parent or access type,
and its 404s) are exercised only against the real server. Do not read the gap as "the mocks
are wrong" — read it as the reason `RUNTIME-ACCEPTANCE.md`'s client section exists, and do not assume mock parity is
total when adding a branch that depends on one of them.

### CoreTrack shared parts live in `src/shared/coretrack/`

Record pages are composed from `src/shared/coretrack/` (`components/`, `lib/`, `api/`), not rebuilt per
module. Import with `@shared/coretrack/components/<Name>` and `@shared/coretrack/lib/<file>`. The parts:
`RowActionsMenu` (with `lib/rowActions`), `FormSection`, `RecordPageShell` (with `SignaturesPanel`,
`FactsStrip`, `LockBanner`), `StatusBadge`, `SummaryTiles`, `CheckTileGroup`, `PeriodPicker`,
`ExportCsvButton`, `SignatureDialog` (with `SignHerePad` and `SavedSignatureList`), `FileDropzone`,
`RichTextField`, `RecordBoundary`, and the preview/HR bars. In development, `/dev/components` shows
each one; the page is not in the production build.

- **A record that is missing or out of scope shows the not-found page.** Wrap the record view in
  `<RecordBoundary error={query.error}>`; it renders `NotFoundPage` for `isNotFound(error)` (an
  `ApiError` with status 404) and never mentions "forbidden". Mutation 404s are not covered: handle
  them in the module.
- **Type-based pages use `AccessTypeGuard`** (`anyOf` / `allOf` access type codes). It reads the
  EFFECTIVE access types, so an Admin preview narrows it. Use `PermissionGuard` for anything a
  `[HasPermission]` string already covers.
- **Row actions are writes unless flagged `readonly: true`** (destructive ones always are). Writes are
  left out in HR view-only mode and during an Admin preview. `useIsReadOnlyView()`
  (`lib/readOnlyView.ts`: previewing, or every effective type is HR_PERSONNEL, as on the server) is the
  one signal; `RowActionsMenu`, `SignatureDialog` and the header's mode bar default to it, and a
  `readOnly` prop can only add read-only.
- **`RichTextField` is client-only.** Server-side HTML sanitising is the first storing module's duty.
- **CSV export** guards against formula injection (`=`, `+`, `-`, `@` prefixes).
- **Downloads go through the client as blobs**, so the preview header is sent.
