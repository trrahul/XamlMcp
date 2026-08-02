# Performance harness

The local harness measures XamlMcp's inspection path. Raw BenchmarkDotNet output belongs under
`artifacts/` and must not be committed.

Run the microbenchmarks in Release:

```powershell
dotnet run -c Release --project tests/XamlMcp.Benchmarks -- --artifacts artifacts/benchmarks
```

`TreeFingerprintBenchmarks` exercises 100, 500, 1,000, and the 10,000-node fingerprint ceiling.
`ProtocolSerializationBenchmarks` measures the same payload sizes. Scenario reports produced by
`xamlmcp run` contain per-step elapsed milliseconds for attach-adjacent public-tool measurements.

Do not create a hosted performance gate until five equivalent runs have a coefficient of variation
at or below 10%. Set the first p95 budget to 125% of the reviewed median p95; keep allocation and
payload-size budgets exact where the workload is deterministic.

The repeatable stability gate runs the 10,000-node-bounded fingerprint implementation five times
and records cross-run means and coefficient of variation:

```powershell
pwsh eng/performance/Invoke-PerformanceBaseline.ps1 `
  -Runs 5 `
  -MaximumCvPercent 10 `
  -OutputDirectory artifacts/performance/baseline
```

Raw results remain ignored under `artifacts/`. Review and preserve the resulting `result.json` in
the release evidence bundle; do not convert it into a hosted budget until it is stable.
