# Lume

Control ARGB lighting on compatible ASUS motherboards, adjust fan profiles, and monitor CPU, memory, and drive temperatures on Windows 11 x64. Lume works without MB Manager, Armoury Crate, or ASUS services.

[![Download Lume for Windows 11 x64](https://img.shields.io/badge/Download_Lume-Windows_11_x64-66EBCB?style=for-the-badge)](https://github.com/diogomsouza/lume/releases/latest/download/Lume-Setup-x64.exe)

[All releases](https://github.com/diogomsouza/lume/releases) · [Installer SHA-256](https://github.com/diogomsouza/lume/releases/latest/download/Lume-Setup-x64.exe.sha256) · [Installation](#installation-and-updates) · [Compatibility](#hardware-detection) · [Build instructions](#building-the-installer)

> **Before you install**
>
> [Fan control](#fan-control) depends on the ASUS board, controller, header mapping, and live Q-Fan readings. Lume detects Aura USB lighting independently. The installer requires administrator privileges, includes .NET, registers the LumeFans service, and installs the PawnIO driver if it is missing.

![Lume showing the Storm effect, background and flash colors, fan profiles, and sample fan speeds and temperatures](docs/images/lume.png)

## Language

Lume starts in your Windows display language. It supports English, Brazilian Portuguese, Spanish, German, Italian, French, Japanese, and Simplified Chinese. If your Windows language is unavailable, Lume uses English.

Click the globe in the title bar to change the language of the app and the tray menu. The change takes effect immediately and keeps any unsaved edits. Lume remembers your choice for your Windows account. Select **Use Windows language** to follow Windows again.

## Fan control

The installer includes the **LumeFans** service, [LibreHardwareMonitor 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701), and the official [PawnIO 2.2.0 installer](https://github.com/namazso/PawnIO.Setup/releases/tag/2.2.0). Lume identifies the board and controller automatically. There is no BIOS version requirement. After a firmware update the same checks must still pass.

| ASUS motherboard | Required Nuvoton chip | CPU_OPT sensor | Validation |
| --- | --- | --- | --- |
| TUF GAMING B860M-PLUS WIFI | NCT6701D | Super I/O | Physical mapping and simulation |
| [TUF GAMING B760M-PLUS WIFI D4](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1700/TUF_GAMING_B760M-PLUS_WIFI_D4/E21295_TUF_GAMING_B760M-PLUS_WIFI_D4_UM_WEB.pdf#page=13) | NCT6798D | Super I/O | Simulation only |
| [ProArt B760-CREATOR D4](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1700/ProArt_B760-CREATOR_D4/E21433_ProArt_B760-CREATOR_D4_UM_WEB.pdf#page=13) | NCT6798D | Super I/O | Simulation only |
| [ROG MAXIMUS XI FORMULA](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1151/ROG_MAXIMUS_XI_FORMULA/E14940_ROG_MAXIMUS_XI_FORMULA_UM_V3_WEB.pdf#page=34) | NCT6798D | Embedded controller | Simulation only |
| [ROG MAXIMUS Z790 DARK HERO](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1700/ROG_MAXIMUS_Z790_DARK_HERO/E22500_ROG_MAXIMUS_Z790_DARK_HERO_EM_WEB.pdf#page=25) | NCT6798D | Embedded controller | Simulation only |
| [ROG STRIX Z790-E GAMING WIFI II](https://dlcdnets.asus.com/pub/ASUS/mb/LGA1700/ROG_STRIX_Z790-E_GAMING_WIFI_II/E22929_ROG_STRIX_Z790-E_GAMING_WIFI_II_EM_V3_WEB.pdf#page=24) | NCT6798D | Embedded controller | Simulation only |

Lume checks the [board-specific map](src/Lume.Fans/Ventilation/FanMap.cs) against the [Super I/O channels](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/SuperIOHardware.cs#L4097) and, where applicable, the [embedded controller](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/EC/EmbeddedController.cs#L193). The CPU package temperature, **CPU_FAN**, **CPU_OPT**, **CHA_FAN1**, and **CHA_FAN2** must all report valid values. The three [PWM banks](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Motherboard/Lpc/Nct677X.cs#L83) must start in automatic mode (`0x40`) with the expected temperature source (`0x1C`). A different Q-Fan configuration can prevent control even on a listed board. Pumps and additional headers remain untouched.

**Monitoring only** means Lume can identify named fan sensors but cannot verify the full control configuration. The speed bar remains available and the profile buttons stay disabled. A dash indicates an unavailable reading. Zero means the sensor reported 0 rpm. On other ASUS models, generic labels such as `Fan #1` are insufficient to identify a header.

Choose a profile below the fan preview to apply it immediately. The speed bar shows the main CPU fan and both case fans (**CHA1** and **CHA2**) in rpm. Hover over the bar or click it to see all four readings by header, including the second CPU fan (**CPU_OPT**).

| Profile | Behavior |
| --- | --- |
| **Normal** | Returns all outputs to the Q-Fan settings in the BIOS. |
| **Turbo** | Sets PWM to 75% up to 45 °C, then adds one percentage point per degree of CPU temperature until it reaches 100% at 70 °C. Each update can reduce PWM by at most four percentage points. |
| **Full** | Requests 100% PWM. Actual speed depends on the fan. |
| **Custom** | Click the settings icon next to **Full** to choose a profile for each group. CPU_FAN and CPU_OPT share a PWM signal. CHA_FAN1 and CHA_FAN2 operate independently. |

Lume keeps manual profiles active while it runs in the system tray. **Exit** ends the session and asks Q-Fan to resume control. **Apply and save** affects lighting only. Lume does not reapply fan speeds when you sign in, after a lost connection, or when the PC wakes from sleep.

### Conflicts and safeguards

- **AsusFanControlService is running.** Lume disables the fan controls and leaves ASUS services unchanged. To use Lume for fan control, keep Q-Fan enabled in the BIOS and restart the PC without starting AsusFanControlService. Stopping the service after sign-in can leave the temperature source changed. Avoid running other fan control apps at the same time.
- **Fan service unavailable.** Open the copy of Lume installed in `%ProgramFiles%\Lume`. Check that the `LumeFans` service is running. The service accepts temperature queries and fan commands over separate local channels reserved for the installed executable. The portable build supports lighting only.
- **Invalid sensor reading or control mode.** A session requires valid readings from the CPU temperature sensor, all four tachometers, and the chip's control banks. The temperature source must match the verified Q-Fan source for this board. Lume checks each change against the controller. An invalid reading or interference ends the session and starts returning the channels to Q-Fan.
- **App or service failure.** The app sends a query about once per second. The supervisor ends the session after four seconds without a request. A separate process holds the original values and tries to restore them if it loses the supervisor or goes six seconds without a command. Windows is also configured to restart the service after a failure.
- **Fan control process failure.** If the original settings are lost, the service uses a volatile mask to identify the affected channels. If the chip is accessible, free of conflicts, and still in the known manual mode, the service tries to set only those channels to 100% and blocks further changes. **Check the cooling system and restart the PC to restore BIOS control.** Simultaneous failures involving processes, the driver, Windows, or the motherboard can prevent recovery. Check the Windows **Application** log for events from `LumeFans`.

## Temperatures

The bar below the fan speeds shows the CPU package temperature (**CPU**), the hottest memory module (**RAM**), and the hottest solid-state drive (**SSD**). Click it to see the current, minimum, and maximum temperatures for each sensor.

- **Overview** lists the CPU package, the hottest core, the average core temperature, each memory module, and drives that report temperatures, including compatible external hard drives.
- **CPU cores** lists individual cores, grouped by performance and efficiency when available.

The tray icon shows the Lume logo by default. To display the CPU temperature instead, right-click the icon and select **Show CPU temperature**. Clear the option to restore the logo. The change takes effect immediately. Lume saves each user's preference in `%LOCALAPPDATA%\Lume\bandeja.json`. In either mode, hover over the icon for a summary of CPU, RAM, and SSD temperatures.

Monitoring continues while the window is hidden. Minimum and maximum values cover the period since the first reading of the session and reset when you exit Lume.

The service runs a separate process that reads CPU and memory temperatures through LibreHardwareMonitor about every two seconds. Windows drive queries run in the background every 15 seconds. If a reading becomes unavailable, Lume displays **—** for the current value and keeps the previous minimum and maximum. If the CPU temperature is unavailable, the tray icon reverts to the Lume logo. The monitor tries to reconnect automatically.

## Hardware detection

The title bar shows the motherboard model reported by Windows. Lume reads the USB ID, firmware, and channel map before applying a profile. Hover over the board name to see the firmware, effect channels, and capacity of each output. The capacity is the controller's reported limit. The query cannot determine how many fans or LEDs are physically connected.

- **Tested hardware** — ASUS TUF GAMING B860M-PLUS WIFI with controller `0B05:19AF`, firmware `AULA3-AR32-0309`, and three outputs supporting up to 120 LEDs each.
- **Conditional support** — Lume checks for ASUS motherboard IDs `0B05:18F3`, `1939`, `19AF`, `1AA6`, and `1BED` [listed by OpenRGB](https://github.com/CalcProgrammer1/OpenRGB/blob/master/Controllers/AsusAuraUSBController/AsusAuraUSBController/AsusAuraUSBControllerDetect.cpp). Other boards still need physical testing. A device must pass all the checks below before Lume enables lighting.
- **Protocol** — The device must expose a single compatible HID interface with 65-byte `EC` input and output reports. For `19AF`, the HID usage must be `FF72:00A1`. Supported firmware identifiers follow the format `AULA3-AR32-NNNN`, `AULA3-AR36-NNNN`, or `AULA3-6K75-NNNN`, with four revision digits.
- **Channels** — Lume requires one to three ARGB headers with a confirmed capacity of 1 to 120 LEDs per output. It distinguishes [fixed and addressable channels](https://github.com/CalcProgrammer1/OpenRGB/blob/master/Controllers/AsusAuraUSBController/AsusAuraUSBController/AsusAuraMainboardController.cpp) and maps effect channels separately from direct animation indices. The map must identify each output exactly once. Any fixed channels must precede the ARGB channels, and the mode reading must correspond to an ARGB channel. An ambiguous map blocks lighting commands.
- **Unsupported hardware** — SMBus controllers, 12 V RGB, onboard lighting, RAM lighting, and GPU lighting.

## Installation and updates

1. Download **Lume-Setup-x64.exe** from the [latest release](https://github.com/diogomsouza/lume/releases/latest). The **Source code** archives contain the project source files.
2. If Lume is running, right-click its tray icon and choose **Exit**. Run the installer and approve the administrator prompt.
3. Open **Lume** from the Start menu. The app runs from `%ProgramFiles%\Lume\Lume.exe` with standard user privileges. The desktop shortcut and automatic startup are optional.

<details>
<summary>Verify the download in PowerShell</summary>

Download `Lume-Setup-x64.exe.sha256` from the same release. Run the following commands in the folder containing both files. If the result is `False`, discard the download and check that both files came from the same release.

```powershell
$expected = (Get-Content -LiteralPath .\Lume-Setup-x64.exe.sha256 -Raw).Split(' ')[0]
(Get-FileHash -LiteralPath .\Lume-Setup-x64.exe -Algorithm SHA256).Hash -eq $expected
```

The SHA-256 checksum verifies file integrity. The Lume installer ships without an Authenticode signature. The official PawnIO package has its own signature.

</details>

Setup checks Windows for PawnIO and installs it automatically if the driver is missing. The package is bundled for offline installation. Setup preserves any registered version, even if it is stopped or disabled. If Windows requests a restart, restart before using fan control. In silent mode, exit code `3010` indicates that a restart is required. If you remove the driver later, run the Lume installer again.

Each account has its own profile in `%LOCALAPPDATA%\Lume\perfil.json`. Click **Apply and save** after configuring the lighting for the first time. With automatic startup enabled, Lume starts in the system tray at sign-in. It exits immediately for accounts without a saved profile.

When upgrading from version 1.4 or later, Setup keeps your profile and remembers your previous installation options.

### Migrating from versions earlier than 1.4

If you still have a per-user installation, choose **Exit** from the tray menu. Back up `data\perfil.json` from the old installation and remove the old version under **Settings → Apps → Installed apps**. Copy the backup to `%LOCALAPPDATA%\Lume\perfil.json` before opening the new version. If a profile already exists there, back it up and compare the settings before replacing it. Portable copies keep their own data.

## Using Lume

Open **Lume** from the Start menu or the desktop shortcut. Click the tray icon near the clock to reopen the window. **X** and **Alt + F4** hide the window. To exit the app and stop the lighting animations, right-click the tray icon and choose **Exit**. Windows may place the icon in the hidden icons menu.

### ARGB headers

1. Choose **Synced** above the fan preview to edit the shared profile. To edit one output, choose **Individual** and select **ARGB 1**, **ARGB 2**, or **ARGB 3**. Only detected headers appear. The switch in the upper-right corner turns the current selection on or off.
2. Choose an effect. **Static**, **Breathing**, and **Blink** use a single color. Click the swatch with the hex code to open the color picker or enter a six-digit value such as `#00CC88`. For **Color cycle** and **Rainbow**, edit the color sequence. For **Storm**, select the background and flash colors for each pair.
3. Select a speed for animated effects. Click another output to configure it. Each button previews its color or palette. Hover over it to see the effect name. The preview is illustrative.
4. Click **Apply and save** once to save all settings. Wait for confirmation before closing the window. The profile remembers the last effect even when you turn the LEDs off.

The first time you use **Individual**, each output receives a copy of the shared profile. Switching modes preserves both sets of settings. At sign-in, Lume restores the mode selected when you saved. Older profiles open in **Synced** mode and convert to the new format only when you save. Earlier versions cannot read the new format.

The number identifies the controller output. Fans connected to the same header receive the same signal. To identify a group of fans, turn off one output, apply the change, and see which LEDs turn off. If the number of detected outputs changes, Lume pauses automatic restoration of individual profiles until you review the outputs and save again.

Automatic startup runs `Lume.exe --login`, restores the saved profile, and keeps the tray icon visible even when the LEDs are off. During startup, the controller may display a rainbow until you sign in to Windows. Avoid running other RGB apps at the same time. Lume tries to restore direct mode when the device wakes from sleep.

## Palettes

Each effect stores its own sequence. **Color cycle** and **Rainbow** support one to six colors. A single color stays solid. **Storm** supports one to five pairs of background and flash colors.

Click a swatch to edit it. Click **+** to add a color or pair. To reorder the palette, drag a swatch over another and release it at the green insertion line. Press **Esc** or drop the swatch outside the palette to cancel. The three-dot menu lets you edit, add, move, and remove entries. You can always edit the last color or pair. To remove it, add another one first.

- **Color cycle** moves through the sequence and fades smoothly back to the first color.
- **Rainbow** spreads the sequence around the ring and moves the colors along it.
- **Storm** shows the background on the left and the flash in the circle with the lightning bolt. Click **+**, choose the background, then choose the flash. Canceling either step discards the new pair. Drag either swatch to move the whole pair.

### Storm timing

Use **−** and **+** or enter whole seconds to adjust **Time per pair** (1–3,600 s) and **Transition** (0–600 s). These fields stay at the bottom of the Storm controls. Timing takes effect once you add a second pair and applies to all pairs in the current selection.

By default, each pair stays active for 20 seconds. The background and flash then fade to the next pair over 2 seconds. Set the transition to 0 for an immediate switch. After the last pair, the animation returns to the first. **Flash rate** changes only how often lightning strikes. **Fast** follows the timing observed in the reference video. The other two speeds space the flashes farther apart. The strike position changes with each repetition.

When you open an older Storm palette, Lume pairs each flash with the original background. If the palette had only one color, Lume uses a darker shade for the background and the original color for the flash. Click **Apply and save** to keep your changes.

### How effects run

Lume animates **Color cycle**, **Rainbow**, and **Storm** in a single background process. It sends frames only to enabled outputs using those effects. The ASUS controller handles **Static**, **Breathing**, and **Blink**. Each output repeats blocks of eight LEDs to match the Corsair RS120 ARGB front fans. The CPU cooler may have a different physical LED layout.

## Project structure

| Path | Contents |
| --- | --- |
| `Lume.slnx` | WPF app, Windows service, and test project |
| `src/Directory.Build.props` | Version, build and publish settings, and shared file links for both executables |
| `src/Shared` | Fan control and temperature protocols compiled into both executables |
| `src/Lume/Views`, `Controls`, `Styles`, and `Assets` | Windows, controls, styles, and images |
| `src/Lume/Lighting` | Profiles, palettes, animation, Aura USB communication, and measurements |
| `src/Lume/ServiceClient` | Fan service communication and temperature monitoring |
| `src/Lume/Tray` and `Storage` | System tray integration and settings storage |
| `src/Lume.Fans/Hosting` | Service registration, hosting, connections, and process supervision |
| `src/Lume.Fans/Ventilation` and `Temperatures` | PWM control, session recovery, and sensor readings |
| `tests/Lume.Tests/Lighting` | Profile, animation, and Aura protocol tests that run without a physical controller |
| `installer/Lume.iss` | Inno Setup 6 installer script |
| `installer/PawnIO.iss` | Fan driver detection and installation |
| [`.github/workflows/release.yml`](.github/workflows/release.yml) | GitHub release build and publication |
| `scripts` | Build, installation, and measurement scripts |
| [`licenses`](licenses) | Third-party licenses and notices |

The local folders `app/`, `data/`, `design/`, `dist/`, and `installed/` are excluded from version control.

## Building the installer

On Windows x64, install the exact [.NET SDK](https://dotnet.microsoft.com/download/dotnet/11.0) version specified in [global.json](global.json), the [.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0) for tests, and [Inno Setup 6.7.3](https://github.com/jrsoftware/issrc/releases/tag/is-6_7_3). Both executables target `net10.0-windows`. The pinned SDK keeps dependency restoration compatible with the `packages.lock.json` files.

From the repository root, run the build script in PowerShell 7 or later.

```powershell
.\scripts\Build-Installer.ps1
```

Use `-Compiler` to specify a different path to `ISCC.exe`. The script restores dependencies in locked mode, runs the tests, and prepares the app and service under `installer\obj`. It writes `Lume-Setup-x64.exe` and `Lume-Setup-x64.exe.sha256` to `dist`. The build leaves existing profiles and shortcuts intact.

On the first build, the script downloads the official PawnIO installer to `installer\obj\pawnio\2.2.0`. Every build verifies the pinned SHA-256 checksum and the Authenticode signature. Setup checks the SHA-256 checksum again before running the package.

To build and open the same setup wizard, run `.\scripts\Install.ps1`. The distributed installer works without the source code.

## Publishing a release

Pushing a stable tag in the format `vMAJOR.MINOR.PATCH` triggers the [release workflow](.github/workflows/release.yml). GitHub Actions uses the repository's automatic token. Only the release job has write access.

1. Set `Version` in [src/Directory.Build.props](src/Directory.Build.props) and push the commit to GitHub.
2. Create and push the matching tag on the release commit. For version 1.9.0, run the following commands.

   ```powershell
   git tag -a v1.9.0 -m "Lume 1.9.0"
   git push origin v1.9.0
   ```

3. Follow the run on the **Actions** tab. The workflow checks the tag, runs the tests, builds the installer on Windows, and verifies its version and SHA-256 checksum before creating the release. It uploads only the installer and the checksum file as release assets.

Keep both filenames unchanged across releases so the download links continue to work. If you publish from another repository, update the `diogomsouza/lume` links in this README.

## Development

Run `.\scripts\Build.ps1` to create a portable build that requires .NET Desktop Runtime 10 x64. The script creates `app\Lume.portable`, which directs the app to store its data in the `data` folder next to `app`. The installer omits this marker. Choose **Exit** from the tray menu before switching copies.

To run just the tests, use `dotnet test Lume.slnx -c Release`.

## Performance

Choose **Exit** from the tray menu, build the portable version, and run `.\scripts\Measure.ps1` in PowerShell. The script stops the animation process, runs Color cycle, Rainbow, and Storm at **Fast** for a 3-second warm-up and a 30-second sampling period, then restores the saved profile. The lights will change during the test. The raw reports are `data/medicao-4.json`, `data/medicao-5.json`, and `data/medicao-13.json`.

## Troubleshooting and removal

- If the color does not change, check the message in the window. For sign-in issues, check `%LOCALAPPDATA%\Lume\ultima-execucao.txt`. To repeat the sign-in restore, choose **Exit** from the tray menu and run `.\Lume.exe --login` in the installation folder.
- For a local diagnostic report, run `.\Lume.exe --detect` in the installation folder and open `%LOCALAPPDATA%\Lume\controlador.txt`. The command reports the motherboard and detected channel map or explains why detection failed. It leaves lighting and the saved profile unchanged. During an animation, it reads the summary published by the process already controlling the LEDs.
- If the device is unavailable, check whether another RGB app is running. The controller reports the mode of one channel per query. When applying a profile, Lume also verifies the stored color for each output running Static, Breathing, or Blink. The USB response cannot identify which fans are connected.
- To uninstall Lume, choose **Exit** from the tray menu, then go to **Settings → Apps → Installed apps → Lume → Uninstall**. Uninstalling removes the LumeFans service and keeps the PawnIO driver. Each user's profile remains in `%LOCALAPPDATA%\Lume`.

## License

Lume is distributed under the [MIT License](LICENSE). Copyright © 2027 Diogo Martins de Souza.

Third-party components retain their own licenses. See the notices for [HidSharp](licenses/HidSharp.txt) and [fan control components](licenses/Ventilacao.txt). Lume bundles the official [PawnIO](https://pawnio.eu/) package [unchanged](https://github.com/namazso/PawnIO.Setup/issues/13#issuecomment-7289048746). The installed `licenses` folder also contains the .NET notices.
