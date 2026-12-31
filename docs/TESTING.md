# Testing

## Running

```sh
dotnet test Library.sln                # xUnit and FsCheck tests
dotnet run --project scripts/Check --  # every gate, as CI and the factory run it
```

## Policy

- Line coverage of the library (measured by coverlet) must stay at or above 80 %; the gate fails below it. Files that a source generator writes (`*.g.cs`, `*.generated.cs`) do not count.
- Tests exercise the public API and assert observable effects: returned values, thrown exceptions, and their messages.
- Tests are deterministic and use no network beyond `127.0.0.1`, no remote service, no GPU, and no real model.
- Each bug fix starts with a failing test that reproduces it.

## Tiers

The test project runs locally with `dotnet test Library.sln` against an in-process HTTP server on `127.0.0.1`. The tests use in-memory `ActivityListener` and `MeterListener` exporters.

## Layout

Tests live in `tests/` in the namespace `Trysac.DotnetGenaiTelemetry.Tests`.

- `tests/GenAiTelemetryHandlerTests.cs` covers the handler behavior, including `StreamingBodyIsUnchanged`, `FirstEventArrivesBeforeTheSecondIsSent`, `StreamedUsageIsRecordedOnlyWhenPresent`, and `OneLineRegistrationRecordsTelemetry`.
- `tests/ConsoleExampleTests.cs` covers the console example, including `ConsoleExamplePrintsTrace`.
- `tests/LocalServer.cs` provides the in-process local HTTP server on `127.0.0.1` with a free port.
- `tests/TelemetryCapture.cs` provides the in-memory `ActivityListener` and `MeterListener` exporters.
- `tests/TelemetryTestGroup.cs` defines the shared test group used by the telemetry tests.
