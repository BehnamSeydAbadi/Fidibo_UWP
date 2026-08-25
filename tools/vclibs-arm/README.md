# ARM VCLibs (Windows 10 Mobile)

Debug startup needs `VCRUNTIME140_APP.dll` from:

`Microsoft.VCLibs.140.00.Debug` (ARM) → `Microsoft.VCLibs.ARM.Debug.14.00.appx`

Modern Windows SDKs only ship x86/x64/ARM64 VCLibs. These ARM32 packages were restored into:

- `ExtensionSDKs\Microsoft.VCLibs\14.0\AppX\Debug\ARM\`
- `ExtensionSDKs\Microsoft.VCLibs\14.0\AppX\Retail\ARM\`

Also set `SDKManifest.xml` FrameworkIdentity **MinVersion** to `14.0.30035.0` (the ARM package version). Leaving it at `14.0.33519.0` causes deploy error **DEP0700 / 0x80073CF3** (dependency validation).

## Deploy to Lumia (one-time)

On the PC, with the phone USB-connected and Developer Mode on:

```bat
"C:\Program Files (x86)\Windows Kits\10\bin\10.0.15063.0\x86\WinAppDeployCmd.exe" install -file "%~dp0Microsoft.VCLibs.ARM.Debug.14.00.appx" -ip 127.0.0.1
"C:\Program Files (x86)\Windows Kits\10\bin\10.0.15063.0\x86\WinAppDeployCmd.exe" install -file "%~dp0Microsoft.VCLibs.ARM.14.00.appx" -ip 127.0.0.1
```

Or run `deploy-to-lumia.cmd` in this folder (may need “Run as administrator”).

Then in Visual Studio 2017: **ARM** + **Device** + **Debug** → Rebuild → Deploy.
