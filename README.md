# cysirt.foundation

Shared .NET base library for Windows tools, used by the CYSIRT Kraken forensic data collector. It provides logging, caching, entropy calculation, Windows privileges, console support, WMI queries and SQLite access, and works in trimmed single-file applications.

## What it provides

- **Logging:** thread-safe logging to the console and to files, with levels and scopes. Control characters are escaped, so logged data can't forge log entries or inject terminal sequences.
- **Caching:** thread-safe in-memory caches that create each value only once
- **Entropy:** Shannon entropy of binary data, calculated incrementally
- **Windows privileges:** elevation check and enabling of token privileges
- **Console:** virtual terminal sequences and true colors
- **WMI:** WQL queries with results in .NET types, without the COM support of .NET that trimming switches off
- **SQLite:** creating, writing and reading databases with the SQLite library of Windows, no extra dependency (Windows 10, Windows Server 2016 and later)
- **Helpers:** ISO 8601 UTC timestamps, one-line exception messages and durations

## Requirements

Windows. The library is built into the self-contained executables that use it, so the systems they run on need no .NET installation.
## Related projects

- [cysirt.kraken.console](https://github.com/cysirt/cysirt.kraken.console): forensic data collector, console edition
- [cysirt.kraken.ui](https://github.com/cysirt/cysirt.kraken.ui): forensic data collector, UI edition
- [cysirt.kraken.core](https://github.com/cysirt/cysirt.kraken.core): collection engine

## License

MIT License, see [LICENSE](LICENSE).
