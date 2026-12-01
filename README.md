# shwng's Auto Stances

Automatic weapon stances for SPT 4.1.x. The weapon moves between **High Ready**, **Low Ready**, **Canted** and **Tucked** on its own, based on what you're doing, on physical springs that stay stable at any frame rate.

- **What it does, settings, install:** [AutoStances/README.md](AutoStances/README.md)
- **Download:** see [Releases](../../releases)
- **Building and code layout:** [AutoStances/DEVELOPMENT.md](AutoStances/DEVELOPMENT.md)

## Building from source

The project references the game's and SPT's DLLs, so it builds against an SPT install. Clone it two folders below the game folder (for example `<SPT>\dev\`), or pass the path:

```powershell
cd AutoStances
dotnet build -c Release -p:GameDir="X:\SPT"
```

Offline tests (no game needed):

```powershell
dotnet run --project AutoStances.Tests
```

## License

[CC BY-NC 4.0](LICENSE): free to share and adapt with credit, no commercial use.
