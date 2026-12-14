# Checking the code signature

Every official release of Modern XAMPP Control Panel is code-signed, so you can check that the file you have is
the one that was released and that nobody changed it on the way.

Official releases come from one place only: the
[releases page](https://github.com/ClearanceClarence-Software/Modern-XAMPP-Control-Panel/releases) of this
project, and the update inside the panel, which downloads from the same page. Only the project's maintainer
signs them. A copy from anywhere else, or one signed by anyone else, is not an official release; do not run it.

## Checking a signature

Right-click `XamppControl.exe`, choose **Properties**, and open the **Digital Signatures** tab. Or in PowerShell:

```powershell
Get-AuthenticodeSignature .\XamppControl.exe | Format-List Status, SignerCertificate
```

`Status` must say `Valid`. The publisher starts with "Open Source Developer", which is the fixed naming of
Certum's open source code-signing certificate.

## Checking the download

Each release also has a `.sha256` file next to the zip. To compare:

```powershell
Get-FileHash .\ModernXamppControlPanel-<version>-win-x64.zip -Algorithm SHA256
```

The result must match the content of the `.sha256` file.

## SmartScreen

Windows SmartScreen builds reputation for a new signature as people download and run it, so a new release may
show a warning that names the publisher instead of "Unknown publisher". Choose **More info › Run anyway** after
checking the signature as above.

## Builds of your own

The source is open, and you are welcome to build it (see "Building from source" in the README). Such a build is
unsigned. That is expected: the signature belongs to the official releases, and the signing key is not shared.
