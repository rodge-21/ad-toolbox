# AD Toolbox

A Windows desktop application for everyday Active Directory administration, with Microsoft Entra features in active development.

AD Toolbox began as a way to shorten repetitive account-support workflows: finding a user in Active Directory Users and Computers, navigating organizational units, and resetting a password after receiving a support ticket. It grew from an idea to bring useful PowerShell workflows, including password generation, into a single graphical interface.

The project is developed with AI assistance from GitHub Copilot and Microsoft Copilot. I am an IT administrator rather than a software developer by profession; I define the workflows, test the behavior, investigate failures, and iterate on the implementation.

> **Project status:** Development / public release preparation. The source builds, but the full application has not yet completed public-release integration testing. Do not assume every feature is production-ready.

## Features

### Active Directory

The source includes workflows for:

- Connecting to traditional Active Directory environments
- Searching and inspecting users, computers, and groups
- Resetting passwords and working with generated passwords
- Discovering and unlocking locked-out accounts
- Cloning users, including attribute and group-copy options
- Managing group memberships and moving directory objects between OUs
- Bulk user import with CSV template generation and progress UI
- Saved connection profiles and audit-log views

These are implemented areas of the application, **not a claim that each workflow has been independently validated in the public build**.

### Microsoft Entra (preview)

The experimental Graph branch also includes:

- Interactive Microsoft identity sign-in using MSAL
- User-configured tenant ID and application (client) ID
- Tenant and user discovery
- User creation and group assignment workflows
- User/group membership navigation and management
- Device search and details

Entra features remain **preview** pending end-to-end validation in a suitable test tenant. Required delegated Microsoft Graph permissions and tenant consent depend on the operation and tenant configuration.

## Technology

- C# and .NET 10
- Avalonia desktop UI
- Microsoft.Identity.Client (MSAL) for interactive Entra sign-in
- Active Directory APIs and PowerShell integration
- Local JSON connection-profile storage
- xUnit tests

## Requirements

### Build from source

- Windows development environment
- .NET 10 SDK
- Access to restore NuGet packages

### Run and connect

- Access to an Active Directory domain controller for on-premises AD features
- Appropriate account permissions for the requested operations
- For Entra features: an appropriate app registration/client ID, tenant ID, network access, and delegated permissions/consent

Some workflows depend on Windows APIs or Windows-specific behavior. Other operating systems are **not claimed as tested**.

## Getting started (source build)

From the repository root:

```powershell
dotnet restore .\ADToolbox.slnx
dotnet build .\ADToolbox.slnx --configuration Release
dotnet run --project .\ADToolbox.UI\
```

If `dotnet` is not on PATH, invoke your installed SDK by its full path instead.

There is no published installer or downloadable release package for this public copy yet. Release instructions will be added after packaging and validation.

## Connections

### Active Directory

Use the application's connection manager to configure the AD environment and connect using credentials authorized for the operations you intend to perform. Saved profiles help prefill connection details; they are not a substitute for authentication or authorization.

### Microsoft Entra (preview)

Create or select a tenant connection profile with your own tenant ID and public client application ID. Authentication is interactive through MSAL. The application does not require a hardcoded organization-specific tenant.

The connection manager stores profile information in a local JSON file under `%APPDATA%\ADToolbox\connections.json`. Treat local profile and diagnostic files as environment-specific data; do not commit them to a public repository.

## Testing and validation

The independent public workspace has so far:

- Built successfully with .NET 10 in Release configuration.
- Resolved the targeted NuGet dependency warnings associated with `System.Security.Cryptography.Pkcs` and `Microsoft.Identity.Client`.
- Passed **2 xUnit tests** for bulk-import CSV template file creation and its explicit-save behavior.

These two tests do **not** validate the full UI, all AD operations, Entra workflows, or the graphical Save File dialog's cancellation path. Additional integration and manual tests are needed before a general release.

Run the current UI tests:

```powershell
dotnet test .\ADToolbox.UI.Tests\ADToolbox.UI.Tests.csproj --configuration Release
```

## Security and limitations

- Review the source and test in a non-production environment before performing directory changes.
- Use least-privilege accounts and follow your organization's approval and identity-verification processes.
- Graph authentication requires correctly configured permissions; some actions may require administrator consent.
- The application writes local connection-profile information and may write diagnostic logs under `%APPDATA%\ADToolbox`.
- Do not publish real connection profiles, account data, logs, credentials, or tokens.
- A successful build does not guarantee a feature works in every AD or Entra environment.
- Remaining compiler warnings and untested workflows are being reviewed as development continues.

## Repository structure

```text
ADToolbox.Core/             Core models and services
ADToolbox.UI/               Avalonia application
ADToolbox.UI.Tests/         xUnit tests
ADToolbox.PasswordHarness/  Password workflow test harness
ADToolbox.slnx              Solution
```

## Development approach

This project started with a practical support problem, not a plan to become a software developer. I use AI tools to help implement ideas, but I guide the workflow design, evaluate what actually happens in the application, test changes, and troubleshoot until the behavior matches the goal.

The longer story behind the project will live on [rmojado.cc](https://rmojado.cc).

## License

**To be determined before public distribution.** Do not assume this repository is licensed for reuse until a license is added and rights to publish the code are confirmed.

## Disclaimer

This project is under development. Use at your own risk. Review and test the software before using it in any environment.
