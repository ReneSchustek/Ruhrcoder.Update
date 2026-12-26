# Messwerte

| Datum | Fassung | Messung | Paket | Wert |
|---|---|---|---|---|
| 2026-12-26 | 0.1.0 | Signaturprüfung | 5 MB | 3,7 ms |
| 2026-12-26 | 0.1.0 | Signaturprüfung | 100 MB | 56 ms |
| 2026-12-26 | 0.1.0 | Version lesen und vergleichen | – | rund 0,1 µs |

Aufruf: `dotnet run --project benchmarks/Ruhrcoder.Update.Benchmarks -c Release -- --filter *`
