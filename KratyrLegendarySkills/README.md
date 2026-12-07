# Kratyr Legendary Skills

See the [release README](thunderstore/README.md) for settings, installed config paths, and commands.

`SkillProgression.cs` defines cap, XP, and death-loss rules. `GameSkillPatches.cs` applies them to native skill records, `SkillEffects.cs` extends verified gameplay formulas, and `SkillConfigSync.cs` exchanges host settings. Skills window presentation and admin commands live in their own modules.

Build against a local Valheim and BepInEx profile.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
dotnet run --project .\Tests\ProgressionChecks.csproj
```