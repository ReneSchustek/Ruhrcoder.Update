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

## ZIP packages

For applications without a setup, add `AddRuhrcoderZipUpdate()` and set `ExecutableName`; `IsSetupAsset` has to match the ZIP. Releases need `<name>.zip`, `.zip.sha256` and `.zip.sig`.

```csharp
// First thing on startup: is this process the helper that replaces the files?
if (UpdateApplyArgs.TryParse(Environment.GetCommandLineArgs(), out UpdateApplyArgs apply))
{
    await applier.ApplyAsync(apply, cancellationToken);
    return; // the helper has started the updated application
}

UpdateStageResult staged = await zipInstaller.StageAsync(result.Asset!, progress, cancellationToken);
if (staged.Update is not null && await applier.StartAsync(staged.Update, AppContext.BaseDirectory, cancellationToken))
{
    // close the application so the helper can replace it
}
```

`FindPendingAsync` returns an update staged earlier. Before anything is applied, every file of the staged folder is checked against what was recorded after verification. Files listed in `PreservedFiles` are never overwritten.

## Development

```sh
dotnet test Ruhrcoder.Update.slnx
dotnet pack src/Ruhrcoder.Update -c Release
dotnet run --project benchmarks/Ruhrcoder.Update.Benchmarks -c Release -- --filter *
```

Tests that touch the file system live in `tests/Ruhrcoder.Update.Tests.Integration`. Line coverage is above 95 %; what remains uncovered needs a locked file, a real process start or a cancellation at an exact moment.

## License

MIT, see [LICENSE](LICENSE).
