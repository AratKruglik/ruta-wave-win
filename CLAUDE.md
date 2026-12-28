# RutaWave for Windows

- Build and test the neutral projects (any OS): `dotnet test --solution RutaWave.Neutral.slnf`
- Full solution (Windows only): `dotnet build RutaWave.slnx -p:Platform=x64` (or `ARM64`)
- Never reference a Windows API outside `src/RutaWave.App`.
- Port tests with the code: same names, same cases.
- The macOS reference lives in `../ruta-wave-mac` at commit `d267d5c`; read it, never change it.
- Never route the user's password through app code.
