# ServYo

A simple FTP / SFTP / SCP server for Windows, with an Ubuntu-style interface.

- FTP, SFTP and SCP in one app; pick the protocols you want and press **Start**.
- Serves a single folder, sandboxed so clients cannot escape it.
- One private login (username + password; the password is never written to disk)
  plus optional anonymous login.
- Per-login permission levels: **Full access**, **Can upload**, or **Read only**,
  enforced across FTP, SFTP and SCP.
- Live activity log and transfer indicators; optional Windows Firewall rules.
- Interrupted FTP and SFTP transfers resume automatically.

## Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
build.bat
```

This produces a single self-contained `dist\ServYo.exe` (no .NET install needed
to run it). Or build directly:

```
dotnet publish SimpleFtp.csproj -c Release
```

## Licence

ServYo's own source code is Copyright (c) 2026. All rights reserved. No licence
is granted to reuse or redistribute it; it is published here for reference only.

ServYo bundles the Ubuntu typeface, which is Copyright 2011 Canonical Ltd. and is
licensed separately under the Ubuntu Font Licence 1.0. See
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) and
[`Fonts/LICENCE-Ubuntu-Font.txt`](Fonts/LICENCE-Ubuntu-Font.txt).

"Ubuntu" is a registered trademark of Canonical Ltd. ServYo is an independent
project and is not affiliated with, authorised by, or endorsed by Canonical Ltd.
