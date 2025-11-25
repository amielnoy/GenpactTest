# GenPactPlaywrightTest

## Prerequisites
- .NET 9 SDK
- PowerShell (`pwsh`) on PATH (used by Playwright tools)
- Allure CLI on PATH 



## Run tests (headful Playwright, with tracing)
```bash
dotnet test --settings playwright.runsettings
```

## View Playwright traces
- Traces are written per test under `TestResults/.../traces/` and also copied to `bin/Debug/net9.0/traces`.
- Open a trace with Playwright CLI:
```bash
pwsh bin/Debug/net9.0/playwright.ps1 show-trace "bin/Debug/net9.0/traces/<trace-file>.zip"
```

## Allure report
Tests emit results to `allure-results` at the repo root.
Generate and serve the report:
```bash
allure generate allure-results -o allure-report --clean
allure open allure-report
```

## Helper script
`run-allure.sh` cleans previous outputs, runs tests, generates, and serves Allure:
```bash
./run-allure.sh
```
