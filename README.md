# Dell BIOS Tool

A dark-themed Windows desktop utility for inspecting and editing Dell BIOS/SPI flash images.  
Built with .NET 10 WinForms — **Windows only, no installation required**.

---

## ⬇️ Download

Go to the [**Releases**](https://github.com/negoti8za/DellBiosTool/releases) page and download the latest `DellBiosTool.zip`.  
Extract anywhere and run **`DellBiosTool.exe`** — no installer, no .NET runtime needed (self-contained).

---

## What it can do

| Feature | Description |
|---|---|
| **Extract BIOS from Dell EXE** | Pulls the raw BIOS binary out of a Dell update EXE (zlib / gzip / raw PE overlay strategies) |
| **Browse BIOS structure** | Tree view of Intel Flash Descriptor regions and UEFI Firmware Volumes |
| **Hex viewer** | Dark hex view of any selected region |
| **Service Tag editor** | Find all occurrences of the service tag in the image and patch them to a new value |
| **Windows OEM key editor** | Read and replace the embedded Windows product key stored in the MSDM ACPI table |
| **Flash Region Merge** | Combine regions from two full SPI chip dumps (e.g. replace just the BIOS region while keeping your own ME/GbE) |

---

## Supported systems

### Confirmed working
- **Dell OptiPlex 7060** — designed and tested on this platform

### Should work on
The tool works on any system whose BIOS update EXE packages the firmware as a zlib/gzip blob in the PE overlay, and any SPI image with a standard Intel Flash Descriptor.  This covers most **Intel 8th-generation (Coffee Lake)** based Dell desktops and laptops, and likely many others in the OptiPlex / Latitude / Precision lines:

- OptiPlex 3060 / 5060 / 7060 / 7460 / 7760
- Latitude 5490 / 7490 / 5590 / 7390 / E-series
- Precision 3430 / 3630 / 5530 / 7530
- XPS 8930, XPS 15 9570

### Flash Region Merge
Requires a **full SPI chip dump** (typically 16 MB or 32 MB) from a CH341A, Flashrom, or similar programmer.  
Works on any platform using the Intel IFD format — Sandy Bridge through Alder Lake (and beyond).

### Service Tag / Windows Key
- Service tag editing works on any system where the tag is stored as ASCII in the BIOS image.
- Windows key editing works on any UEFI BIOS containing an MSDM ACPI table.

---

## How to use

### 1 — Open a BIOS image

**Option A — Extract from a Dell update EXE:**
1. Download the BIOS update EXE from Dell's support site for your model.
2. Click **Extract EXE→BIN** (or `File → Extract BIOS from Dell .EXE...`).
3. Select the EXE. The tool will decompress the BIOS payload and prompt you to save it as a `.bin` file.

**Option B — Open a raw binary:**
1. Click **Open BIN** (or `File → Open BIOS .BIN...`).
2. Select a `.bin`, `.rom`, or `.fd` file — either a chip dump or a previously extracted BIOS image.

---

### 2 — Browse the BIOS structure

The left panel shows the **BIOS Structure** tree:
- Flash Descriptor, BIOS Region, Intel ME Region, GbE/LAN Region, PDR Region
- UEFI Firmware Volumes within the BIOS region

Click any node to jump the hex viewer to that region.

---

### 3 — Edit the Service Tag

1. Open `Tools → Service Tag Editor...` (or press **Ctrl+T**, or click **Service Tag…** in the toolbar).
2. Enter the current service tag in the "Current tag" field (the tool will attempt to auto-detect it).
3. Enter the new service tag in the "New tag" field.
4. Click **Scan** to find all occurrences in the image.
5. Review the list — deselect any locations you do not want patched.
6. Click **✏ Patch Selected Occurrences**.
7. Save the modified image with `File → Save` or `Save As`.

> **Service tags** are 7-character uppercase alphanumeric strings (Dell format).  
> The express service code is also shown (the decimal equivalent for phone support).

---

### 4 — Edit the Windows OEM Key

1. Open `Tools → Windows Key Editor...` (or press **Ctrl+W**, or click **Win Key…**).
2. The tool scans for the MSDM ACPI table and shows the current embedded key.
3. If no key is found, the BIOS image does not contain an OEM key.
4. Enter the new key in `XXXXX-XXXXX-XXXXX-XXXXX-XXXXX` format.
5. Click **✏ Write New Key**.
6. Save the modified image.

> The ACPI checksum is recalculated automatically when a full MSDM header is present.

---

### 5 — Merge Flash Regions

This feature lets you build a hybrid SPI image by copying specific regions from one chip dump into another — for example, to upgrade only the BIOS region while keeping your own ME firmware and GbE MAC address intact.

**Requirements:**
- Two **full SPI flash dumps** (same total flash size, e.g. both 16 MB), each containing a valid Intel Flash Descriptor.
- These are raw images produced by a programmer (CH341A + NeoProgrammer / AsProgrammer, Flashrom, etc.) — **not** the Dell update EXE or extracted PFS file.

**Steps:**
1. Open the first SPI dump as the **base image** (File → Open BIN).
2. Open `Tools → Merge Flash Regions...` (or press **Ctrl+M**).
3. Click **Browse…** to select the **source** SPI dump.
4. The region table shows both images side by side. Compatible regions are highlighted green.
5. Tick the regions you want to copy from source into base (BIOS is pre-selected).
6. Click **⚡ Merge Selected Regions** and confirm.
7. The merged image is loaded automatically — save it with `File → Save As`.

> **Typical use:** tick only "BIOS", leave ME / GbE / PDR from the base image.  
> Copying the Flash Descriptor between different machines is dangerous and will prompt a warning.

---

## Building from source

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) on Windows.

```powershell
git clone https://github.com/negoti8za/DellBiosTool.git
cd DellBiosTool

# Run
dotnet run

# Self-contained EXE
dotnet publish -c Release -r win-x64 --self-contained -o publish
```

The built EXE will be in `publish\DellBiosTool.exe`.

---

## ⚠️ Warnings & Disclaimers

> **READ CAREFULLY BEFORE USING THIS TOOL**

1. **Flashing a modified BIOS can permanently brick your system.**  
   Always keep a backup of the original, unmodified BIOS image before making any changes.

2. **This tool modifies raw binary data.**  
   A single wrong byte in the wrong place can render a machine unbootable. Only make changes you fully understand.

3. **The Service Tag is linked to Dell support entitlements.**  
   Changing a service tag to one you do not own may be a violation of Dell's terms of service or your local laws. Only use this to restore your own legitimate service tag (e.g. after a motherboard replacement or corrupt NVRAM).

4. **The Windows OEM key belongs to the original system.**  
   The embedded MSDM key is an OEM licence tied to the original hardware. Transferring it to other machines may violate Microsoft's licensing terms.

5. **Intel ME region.**  
   Never copy the Intel ME region from a different machine. Each ME image is paired to its platform. Mismatched ME firmware can cause instability or a bricked system.

6. **Flash Descriptor.**  
   The Flash Descriptor defines region access permissions and hardware strap settings. Copying it from a different machine (different SKU, region, or revision) can permanently lock or brick the target system. The tool will warn you before allowing this.

7. **This software is provided as-is with no warranty.**  
   The author accepts no responsibility for bricked hardware, data loss, or any other damage resulting from use of this tool.

8. **Requires administrative knowledge.**  
   This tool is intended for technicians, repair professionals, and advanced enthusiasts who understand BIOS/UEFI firmware structure. If you are unsure, do not proceed.

---

## Keyboard shortcuts

| Shortcut | Action |
|---|---|
| Ctrl+O | Open BIN file |
| Ctrl+E | Extract BIOS from EXE |
| Ctrl+S | Save |
| Ctrl+Shift+S | Save As |
| Ctrl+T | Service Tag Editor |
| Ctrl+W | Windows Key Editor |
| Ctrl+M | Merge Flash Regions |

---

## Technical notes

- Intel Flash Descriptor parsed per IFD specification (signature `0x0FF0A55A` at offset `0x10`).
- UEFI Firmware Volumes located by scanning for `_FVH` signature.
- MSDM key located by matching the 20-byte ACPI Software Licensing Structure immediately preceding the 29-character key string.
- EXE extraction scans the PE overlay for zlib (`0x78 xx`), gzip (`0x1F 0x8B`), and Dell PFS (`PFS.HDR.`) signatures.

---

## License

MIT — do whatever you want with it, at your own risk.
