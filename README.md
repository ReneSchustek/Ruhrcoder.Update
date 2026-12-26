# Ruhrcoder.Update

Signed updates for .NET desktop applications: check GitHub releases, download the setup, verify it and start it.

An update is installed only if all of this holds:

- the download comes from GitHub (or a host you list) over HTTPS, also after redirects
- size stays within the limit and the transfer does not stall
- the published SHA-256 matches
- the ECDSA P-256 signature matches the public key built into your application (DER or fixed-width)
- the setup carries the announced version, so an old signed setup cannot pose as a new one
- the file has not changed between verification and start

## Requirements

.NET 10. Releases need three assets: `<name>-setup.exe`, `<name>-setup.exe.sha256`, `<name>-setup.exe.sig`.

## Installation

```sh
dotnet add package Ruhrcoder.Update
```

```csharp
services.AddRuhrcoderUpdate(options =>
{
    options.AppName = "MyApp";
    options.DataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyApp");
    options.PublicKeyPem = UpdateOptions.ReadEmbeddedKey(typeof(App).Assembly, "MyApp.release-public-key.pem");
    options.RepositoryOwner = "me";
    options.RepositoryName = "myapp";
    options.InstallerArguments = "/SILENT";
    // only if your setup is not named <name>-setup.exe
    options.IsSetupAsset = name => name.StartsWith("MyApp-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
});
```

```csharp
UpdateCheckResult result = await checker.CheckForUpdateAsync(cancellationToken);
if (result.IsInstallable)
{
    UpdateDownloadResult download = await installer.DownloadAndVerifyAsync(result.Asset!, progress, cancellationToken);
    if (download.IsVerified && installer.StartInstaller(download.InstallerPath!))
    {
        // close the application so the setup can replace it
    }
}
```

Resolve `IUpdateInstaller` once per update and use the same instance for download and start: only that instance knows the package it has verified.

If your application learns about new versions from its own server, register `AddRuhrcoderUpdateInstaller` instead and add the server to `AdditionalDownloadHosts`.

A check on startup uses `CheckForUpdateAsync`, which is throttled (`CheckIntervalHours`). A check the user asks for uses `CheckNowAsync`. Failed checks are not retried; the next one tries again.

## Development

```sh
dotnet test Ruhrcoder.Update.slnx
dotnet pack src/Ruhrcoder.Update -c Release
dotnet run --project benchmarks/Ruhrcoder.Update.Benchmarks -c Release -- --filter *
```

Tests that touch the file system live in `tests/Ruhrcoder.Update.Tests.Integration`. Line coverage is above 95 %; what remains uncovered needs a locked file, a real process start or a cancellation at an exact moment.

## Known limitations

Installs setup executables only. Replacing files from a ZIP package is not supported yet.

## License

MIT, see [LICENSE](LICENSE).
