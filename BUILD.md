# Build and fixture tests
Use .NET 6 SDK. Extract `StardewModdingAPI.dll`, `smapi-internal/0Harmony.dll` and `smapi-internal/SMAPI.Toolkit.CoreInterfaces.dll` into one local reference folder from SMAPI 4.5.2's Linux inner installer archive (`internal/linux/install.dat`) or the corresponding installed files. Run `./build.sh /absolute/reference/folder`, or `dotnet build src -c Release -p:ReferenceDir=/absolute/reference/folder`. No game binary is bundled or needed for compilation. Install the built DLL with the manifest and i18n directory. Do not include reference binaries, tests, or the source directory in Mods.

For the fixture executable, place the SMAPI 4.5.2 `0Harmony.dll` and `Mono.Cecil.dll` plus `MonoMod.Common.dll` **22.6.3.1** (`lib/net5.0` from the matching NuGet package) in a separate test reference directory. Run `DOTNET_TieredCompilation=0 dotnet run --project tests -c Release -p:ReferenceDir=/absolute/test-reference/folder`. Real SMAPI supplies its own runtime resolver; these extra test DLLs are not installed with the mod. Fixture versions intentionally do not prove actual game startup.

For beta.4 the installer also builds against the equivalent references in the Windows inner archive. Test both translation sets and JIT modes from the repository root with:

```sh
dotnet build tests -c Release -p:ReferenceDir=/absolute/test-reference/folder -warnaserror
for language in zh default; do
  for mode in 0 1; do
    LANG_TEST="$language" DOTNET_TieredCompilation="$mode" dotnet tests/bin/Release/net6.0/MarriageOverhaul.dll
  done
done
```

The optional external source-slice and separate-assembly probes in the report are local review fixtures. Neither upstream mod sources nor game DLLs are distributed here.
