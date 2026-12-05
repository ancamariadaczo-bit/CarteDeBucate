# Backend rules

How the .NET backend of Carte de bucate is built, so an agent puts new code where it belongs instead of guessing. The structure is the one Anca built. Follow it; do not restructure it. Read `principles.md` first; these rules add what is specific to the backend.

## Where code goes

1. **Core holds the logic and knows nothing of the web.** Models go in `Core/Models`, services in `Core/Services/<Area>/` with their interface `I<Name>` in the same folder, validators in `Core/Validation`. No ASP.NET types in Core, so the same logic serves the pages, the API and the tests.
2. **Data code lives in `Core/Data`.** A repository is an interface `I<Thing>Repository` and one class `Database<Thing>Repository` that writes plain SQL with `Microsoft.Data.Sqlite` and named parameters, never string-built SQL. A schema change is a new numbered `DatabaseMigration` in `DatabaseMigrator` with its script in `DatabaseScripts`. Never edit a migration that has shipped, because a database that already ran it will never run it again.
3. **Infrastructure holds the adapters to outside services.** Redis and Resend live in `CarteDeBucate.Infrastructure/Caching/` and `CarteDeBucate.Infrastructure/Email/`, one folder per concern, behind an interface that Core defines. A new adapter goes there too; the file storage and DNS lookup already in Core stay where they are. Core then stays testable without the service.
4. **RecipeExtraction stands alone.** It turns a page's HTML into an `ExtractedRecipe` and knows nothing of users, the database or the app. Core maps its result (`Core/Services/Import`). It can then be tested with HTML alone.
5. **The web project is a thin edge.** MVC controllers go in `Web/Controllers`, JSON controllers in `Web/Controllers/Api` as `<Thing>ApiController` on a route under `api/`. Request and view models go in `Web/Models` and `Web/Models/Api`. Only services that need HTTP, cookies, tokens or templates go in `Web/Services/<Area>`. A controller checks its input, calls a service and turns the result into a response: no SQL and no business rules.
6. **A new file copies its neighbours.** Core, Infrastructure and the tests use no `namespace` line; RecipeExtraction and parts of Web do. A new file does what the files in its folder do, so old code never needs to change.
7. **Every service is registered in `Program.cs` behind its interface.** Anything that touches the current user or the database is scoped; singleton is only for things with no state. Where `AppServiceFactory` already builds a service, build the new one there too. A singleton that holds the current user would show one user's data to another.

## Errors

8. **What a user can cause is a result; what breaks is an exception.** A service returns a result object with `Success` and `Failure` and a code enum, like `RecipePhotoResult`. The controller maps every code to a status in one explicit `switch`. Exceptions are for bugs and broken services; catch them only where you can log and answer, and log once.
9. **Logs carry facts, never secrets.** Use message templates with named values (`{RecipeId}`), not string interpolation. Never log passwords, tokens, keys or email contents.

## Security

10. **Every endpoint says who may call it.** A controller has `[Authorize]` on the class, or on each action when it mixes open and closed actions, like `AuthenticationApiController`. Pages use the cookie, the API uses `JwtBearerDefaults.AuthenticationScheme`. An action open to anyone carries `[AllowAnonymous]`. Each form POST has `[ValidateAntiForgeryToken]`, and login, registration and email endpoints have a policy from `AuthenticationRateLimitPolicies`. There is no global policy, so a controller without the attribute is open to the internet. Current state: `AccountController` and `HomeController` have no `[Authorize]` at all, so their `[AllowAnonymous]` does nothing; do not copy them.
11. **Ownership is checked in the service and in the SQL.** Services read the user from `ICurrentUserContext` and call the `...ByUserId` or `...ForUser` repository methods. Another user's item answers "not found", never "forbidden", so nobody can probe which ids exist. Trap: when no user is set, the services fall back to everyone's data, so an endpoint without a login check exposes all users. Current state: `RecipePhotosApiController` has its `[Authorize]` commented out (CDB-1); do not copy it.
12. **Check input at the edge.** The controller or a validator in `Core/Validation` checks ids, required fields, sizes and content types before the service runs. Any request to a URL a user gave goes through `RecipeImportHttpMessageHandler` and its destination policy, which blocks private network addresses.
13. **No secrets in code or in `appsettings.json`.** `Jwt:Key`, the Resend token and the Redis connection come from environment variables on the host, and from user secrets on a developer's machine. A setting the app cannot run without fails at startup: `?? throw new InvalidOperationException("Jwt:Key is not configured.")`.

## Tests

14. **Tests mirror the code.** They live in `CarteDeBucate.Tests/<Area>` (`Configuration`, `Data`, `Models`, `Services`, `Validators`, `Web`), and extraction tests in `CarteDeBucate.RecipeExtraction.Tests`. A class is `<Class>Tests`, a test is `Method_WhenCondition_ShouldResult`, written with xUnit. Fakes are hand-written in `Tests/Fakes` as `Fake<Thing>`; there is no mocking library. Repository tests run on a real temporary SQLite file, API tests through `WebApplicationFactory`. Run `./scripts/check.sh` before shipping (see Pushing and shipping in `AGENTS.md`).
