# Update notifications

Starting with 2.8.0, LocalSave checks public GitHub releases 60 seconds after
launch. Enable **Start LocalSave when I sign into Windows** for checks after
sign-in. This feature does not automatically enable startup or install a service.
Automatic attempts occur at most once per 24 hours. While running, an hourly
timer checks whether another attempt is due.

Automatic checks and preview releases are enabled by default in this preview.
Change them in **Save settings → Updates... → Use choices → Apply settings**.
Preferences and notification history stay in AppData across upgrades. A newer
version produces one tray notice per version. Save-health warnings take priority.
Windows may suppress tray notices; **Check for updates** is also available in
the tray menu and Privacy & help.

Manual checks work immediately, even if automatic checks are disabled. Offline
failures do not interrupt saving. The checker uses a separate background thread,
TLS 1.2 with normal certificate verification, timeouts, a bounded response and
a fixed public GitHub API endpoint. It ignores drafts, equal/older versions,
and optionally previews. Only this repository's release-tag links are accepted.

In 2.8.2, choose **Check for updates** in Privacy & help or the tray menu. If an update is available, review its version and release notes. Choose **Update** to continue or **Not now** to close the dialog.
After you choose **Update**, LocalSave downloads Setup from GitHub and checks its SHA-256
digest. It waits for current saves, closes, then runs Setup. Compatible installers
restart LocalSave after installation and keep AppData preferences. Windows may
still show its usual security prompts. If a release lacks a verified download
entry, LocalSave offers its release page. Background checks only notify.

GitHub receives your IP address, ordinary request metadata and a generic
LocalSave user-agent. No documents, file names, preferences, license keys or
personal identifier are sent. No GitHub login/token is required. Saving itself
remains local. Disable automatic checks to avoid these requests; manually
checking or opening a release page still contacts GitHub when requested.
