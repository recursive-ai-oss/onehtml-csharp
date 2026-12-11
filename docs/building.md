# Build and test

Requires the .NET 10 SDK.

```
dotnet build -c Release
dotnet test -c Release
dotnet pack -c Release
dotnet publish tests/OneHtml.AotSmoke -r linux-x64 -c Release   # NativeAOT / trim check; use your own RID
```

Build output goes to `artifacts/` in the repo by default. Set the `ONEHTML_ARTIFACTS` environment variable to put it elsewhere.

## Layout

- `src/` the three packages
- `tests/` unit tests and the NativeAOT smoke app
- `bench/` benchmarks against AngleSharp, HtmlAgilityPack and axe-core in Chrome
- `fuzz/` fuzz targets
- `tools/` conformance runners, differentials and generators
- `docs/` the normative behaviour documents

## Layout

- `src/` the three packages
- `tests/` unit tests and the NativeAOT smoke app
- `bench/` benchmarks against AngleSharp, HtmlAgilityPack and axe-core in Chrome
- `fuzz/` fuzz targets
- `tools/` conformance runners, differentials and generators
- `docs/` the normative behaviour documents
