# Engine performance harness

Times and counts allocations for the engine's main operations on SQLite in memory, next to the same reads written by hand over EF Core, so the engine's own share is visible.

```
dotnet run --project benchmarks/Perf -c Release -- 1000
```

- `PERF_POOL=1` registers the DbContext with `AddDbContextPool` instead of `AddDbContext`.
- `PERF_SQL=1` prints the SQL each operation sends.
- `PERF_FIRST=raw` times a first raw EF query before the engine's first call (cold-start comparison).

Numbers move 20-40% between runs on a busy machine. Allocations per operation do not, so compare those first.
