# AD Toolbox

### Active Directory administration without RSAT

AD Toolbox is a Windows desktop application built with C#, .NET 10, and Avalonia UI to simplify everyday Active Directory administration.

It was developed to make common IT support tasks more convenient, particularly when administering Active Directory environments over high-latency connections.

Instead of repeatedly opening Active Directory Users and Computers (ADUC), navigating through organizational units, or connecting to a remote server, AD Toolbox brings frequently used administrative operations into a single graphical interface.

> **No RSAT Required**
>
> AD Toolbox uses .NET directory APIs to communicate directly with Active Directory.
>
> Its core Active Directory functionality does not require Remote Server Administration Tools (RSAT) or the ActiveDirectory PowerShell module.
>
> Network connectivity, valid credentials, and appropriate Active Directory permissions are still required.

---

## Why AD Toolbox?

One of the challenges of administering Active Directory remotely is latency.

For example, an administrator working in the Philippines may need to manage an Active Directory environment hosted in the United States.

Using ADUC through Remote Desktop or RSAT can become frustrating when ordinary interface operations respond slowly.

AD Toolbox was developed to provide a more focused alternative for common tasks.

The original goals were simple:

- Connect and authenticate to Active Directory.
- Search for directory objects.
- Reset user passwords.
- Generate passwords when needed.
- Unlock locked accounts.

The application gradually expanded to include additional administrative functionality.

AD Toolbox is not intended to replace every capability of ADUC.

Its purpose is to simplify frequently performed administration tasks.

---

## Features

### Active Directory

The application includes workflows for:

**Connection and Search**
- Connect to Active Directory domains.
- Authenticate using authorized credentials.
- Search for users, computers, and groups.
- View directory object information.
- Save connection profiles.

**User Administration**
- Reset passwords manually.
- Generate passwords for reset operations.
- Unlock locked accounts.
- View account status and attributes.
- Clone users with selected attributes.
- Copy group memberships during cloning.
- Move users between organizational units.
- Manage group memberships.

**Additional Administration**
- Computer management.
- Group management.
- Organizational unit operations.
- Bulk user import using CSV files.
- Audit-log viewing.

### Microsoft Entra ID (Experimental)

AD Toolbox also contains experimental Microsoft Graph functionality.

Development testing has demonstrated read access to:

- Microsoft Entra users.
- Groups.
- Devices.
- Tenant information.

The source also contains additional Graph-related workflows that have not been fully validated.

**Microsoft Entra integration remains experimental.**

It has not been validated against a corporate production tenant.

Some Graph components request delegated permissions capable of modifying directory information. Review the requested permissions and implementation before enabling the integration in your tenant.

An appropriately configured Microsoft Entra application registration, tenant ID, client ID, and delegated permissions are required.

---

## Technology Stack

| Component | Technology |
|---|---|
| Programming language | C# |
| Framework | .NET 10 |
| Desktop UI | Avalonia |
| Active Directory | .NET directory APIs / LDAP |
| Cloud identity | Microsoft Graph |
| Authentication | Microsoft.Identity.Client (MSAL) |
| Testing | xUnit |
| Source control | Git / GitHub |

### Source Code Language

The AD Toolbox v1 stable repository was reported by GitHub Linguist as:

**C#: 100%**

This represents GitHub's recognized source-code language distribution, not every framework or supporting technology used by the application.

---

## Requirements

### Running AD Toolbox

- Windows x64.
- Network connectivity to an Active Directory domain controller.
- Valid domain credentials.
- Appropriate permissions for the requested operations.

The self-contained Windows release includes the required .NET runtime.

**RSAT and the ActiveDirectory PowerShell module are not required for core Active Directory administration.**

### Building from Source

- Windows development environment.
- .NET 10 SDK.
- Git.
- Access to restore NuGet dependencies.

A controlled Active Directory lab is recommended for testing administrative operations.

---

## Download

### AD Toolbox v1.0.0

A Windows x64 release package has been prepared.

**Release archive:**

`ADToolbox-v1.0.0-win-x64.zip`

The archive contains:

`ADToolbox.exe`

The executable is self-contained and does not require a separate .NET 10 runtime installation.

**Release status:** The package has been built and locally tested but is not yet published as a GitHub Release.

Once the release is published, download it from the repository's Releases section.

### Important

AD Toolbox is not digitally signed.

Windows SmartScreen may display a warning when launching an unsigned executable.

Do not bypass organizational security policies. Review the source code, verify the release checksum, and obtain appropriate approval before running administrative utilities.

---

## Verify Your Download

The prepared v1.0.0 release archive has the following SHA-256 checksum:

```text
77CD30273D3ED54E6F017228DDBE26DAD4197E84D500A35B208DB8A1E4621E75
```

To verify the downloaded ZIP using PowerShell:

```powershell
Get-FileHash ".\ADToolbox-v1.0.0-win-x64.zip" -Algorithm SHA256
```

Compare the resulting hash with the published checksum.

A matching hash confirms that the downloaded file matches the release artifact used to generate the checksum.

It does not independently establish that the application is safe or trustworthy.

---

## Build from Source

Clone the repository:

```powershell
git clone https://github.com/rodge-21/ad-toolbox.git
```

Navigate to the project:

```powershell
Set-Location ".\ad-toolbox"
```

Restore dependencies:

```powershell
dotnet restore ".\ADToolbox.slnx"
```

Build the application:

```powershell
dotnet build ".\ADToolbox.slnx" -c Release
```

Run the desktop application:

```powershell
dotnet run --project ".\ADToolbox.UI\ADToolbox.UI.csproj" -c Release
```

### Publish a Portable Windows Executable

```powershell
dotnet publish ".\ADToolbox.UI\ADToolbox.UI.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -o ".\release-staging"
```

This configuration was used during release preparation.

Native debugging-symbol files may also appear in the publish directory. They are not required for ordinary application execution.

---

## Getting Started

### 1. Launch AD Toolbox

Start the desktop application.

### 2. Configure an Active Directory Connection

Use the connection manager to configure the domain you want to administer.

Authenticate using an account authorized to perform the required operations.

### 3. Search for an Account

Search for an Active Directory user.

Open the corresponding management window to inspect account information.

### 4. Try the Core Features

For initial testing, the recommended workflows are:

1. Reset a password by manually supplying a new password.
2. Reset a password using the generated-password option.
3. Unlock a locked account.

Use fictional accounts in a controlled lab environment.

Do not test administrative changes against production users without appropriate authorization.

---

## Testing and Validation

AD Toolbox has undergone automated testing and Active Directory integration testing.

### Automated Tests

The independent source was built using .NET 10 in Release configuration.

The recorded xUnit test run produced:

```text
Total tests: 2
Passed: 2
Failed: 0
Skipped: 0
```

The existing xUnit tests cover selected bulk-import CSV template behavior.

They do not represent complete automated coverage of every application feature.

To run the tests:

```powershell
dotnet test ".\ADToolbox.UI.Tests\ADToolbox.UI.Tests.csproj" -c Release
```

### Active Directory Integration Testing

The independent application was also tested against a personal Active Directory lab:

`mojadolab.local`

Recorded successful workflows included:

| Test | Result |
|---|---|
| Domain connection and authentication | Passed |
| Directory searching | Passed |
| Password reset with authentication | Passed |
| Account unlocking | Passed |
| Adding users to groups | Passed |
| Removing users from groups | Passed |
| User cloning with attributes and groups | Passed |
| Bulk user import | Passed |

These results reflect the recorded lab integration tests.

They do not guarantee identical behavior across all Active Directory environments.

### Portable Executable

The v1.0.0 Windows x64 executable was successfully published.

Recorded release preparation results:

- Product version: 1.0.0
- Windows x64 self-contained build
- Executable size: approximately 53 MB
- Application launch: Passed

The packaged executable has not been subjected to a complete repeat of every previously recorded integration test.

---

## Security Considerations

AD Toolbox performs administrative operations that may modify Active Directory.

Before using it:

- Review the source code.
- Test in a non-production environment.
- Use accounts with appropriate delegated permissions.
- Follow organizational identity-verification procedures.
- Verify downloaded release files.
- Review Microsoft Graph permissions before enabling Entra functionality.

### Session Management

The application includes session-management functionality designed to invalidate Active Directory sessions and close associated management windows when disconnecting.

This behavior was implemented after testing revealed that management windows could previously remain open following a disconnect.

### Local Data

AD Toolbox may store connection-profile information and diagnostic logs under:

```text
%APPDATA%\ADToolbox
```

Treat these files as environment-specific data.

Do not publish connection profiles, credentials, tokens, account information, or diagnostic logs containing sensitive information.

### Microsoft Graph

The Microsoft Graph integration is experimental.

The current source includes write-capable Graph permission requests and partially developed management workflows.

Do not assume that all Graph functionality is read-only simply because the validated proof of concept focused on retrieving directory information.

Review the implementation and required delegated permissions before connecting it to an organizational tenant.

---

## Known Limitations

- Microsoft Entra functionality remains experimental.
- Microsoft Graph integration has not been validated against a corporate production tenant.
- Some Graph functionality is not covered by integration testing.
- The application is not digitally signed.
- Windows is the supported target platform for the prepared release.
- Build warnings remain under review.
- Compatibility with every Active Directory environment has not been established.
- Administrative operations require appropriate permissions.
- Additional testing is recommended before production use.

---

## Repository Structure

```text
ADToolbox.Core/
    Core models and services

ADToolbox.UI/
    Avalonia desktop application

ADToolbox.UI.Tests/
    xUnit tests

ADToolbox.PasswordHarness/
    Password-generation test harness

ADToolbox.slnx
    .NET solution
```

### Password Harness

`ADToolbox.PasswordHarness` is a small console utility used during development.

It calls the application's password-generation service to produce sample passwords.

It does not connect to Active Directory or reset user accounts.

---

## Contributing and Forking

AD Toolbox is being prepared for public source distribution.

Once the repository is public and an appropriate license has been added, interested developers and IT administrators can review the source and explore possible improvements.

Potential areas for future development include:

- Search performance improvements.
- Additional Active Directory workflows.
- Microsoft Graph integration.
- UI improvements.
- Automated testing.
- Documentation.

Please review the project's license and contribution requirements before redistributing modified versions.

---

## Development Background

AD Toolbox started as an attempt to simplify common Active Directory administration tasks across high-latency connections.

The project was developed using C#, .NET, and Avalonia, with AI-assisted development support from GitHub Copilot and Microsoft Copilot.

Development progressed through directory connectivity, searching, user management, performance investigation, session-security improvements, Microsoft Graph experimentation, and independent lab testing.

For the longer development story, visit:

[**Rodge Mojado's Personal Portfolio**](https://rmojado.cc)

---

## License

AD Toolbox is licensed under the MIT License.

Copyright (c) 2026 Rodge Mojado.

You are welcome to use, study, modify, clone, and fork the project under the terms of the MIT License.

See LICENSE for the complete license terms.

---

## Disclaimer

AD Toolbox is provided for development, testing, and evaluation.

The software is provided without warranty.

Review the source code, verify the release package, and test functionality in a controlled environment before using it for administrative operations.

The developer is not responsible for unauthorized or improper use of the application.