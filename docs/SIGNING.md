# Signing

The binaries are not Authenticode signed yet.

Files to sign: `VencordManager.exe` and the setup. Third-party DLLs keep their publisher's signature.

Order: build, sign the program, build the installer, sign the installer, then compute the SHA-256 sums and update the WinGet manifest.

Check a file with `Get-AuthenticodeSignature <file>`.
