# Proxy page and the connection test

The Proxy page reads the current Windows and WinHTTP proxy settings. It does not set the system proxy.

A saved profile in `%LocalAppData%\UpdateExpress\proxy-profile.json` is only for this app's connection test against `https://www.microsoft.com/`. Saving the profile does not change Windows, Windows Update, WinGet, or the system proxy.

The connection test result is not a verdict for Windows Update or WinGet. The test can succeed while Windows Update or WinGet still fails, and the reverse is also possible.
