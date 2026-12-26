# Changelog

All notable changes to this project are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/), the project uses [Semantic Versioning](https://semver.org/).

## [0.2.0] - 2026-12-26

### Added

- Updates from ZIP packages for applications without a setup: verify, unpack, replace the files and roll back on failure.
- Status `PackageInvalid` for broken or malicious archives.

## [0.1.0] - 2026-12-26

### Added

- Check GitHub releases for a newer version, throttled on startup, immediately on request.
- Download the setup and install it only if checksum, signature and version match.
