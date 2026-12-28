# Genie 5 plugin registry

This folder is the **seed and the contract** for the curated plugin registry.
The live registry is a `registry.json` at the root of the `main` branch of a
separate public repository, `GenieClient/plugin-registry`; Genie reads it from
there, not from this folder. Until that repository exists Genie finds no
registry, and every plugin source is an unchecked one.

## What a listing means

A plugin listed here is pinned to **one release and one SHA-256**. Genie
installs that release only, refuses a download whose bytes do not hash to the
pin, and checks the installed DLL against the pin **every time it loads**. A
DLL that no longer matches is not loaded, and there is no "load anyway".

Merging a change to `registry.json` is the trust decision. A hash says "these
are the bytes someone looked at"; it says that only if someone did.

- A bot may open a pull request that bumps a version and hash when an author
  publishes a release. For a plugin that is not the project's own, **a person
  merges it**, after looking at what changed. Never auto-merge those.
- Doing nothing is safe: users stay on the last pinned release, and an
  unreviewed one is not offered.
- A tag is not enough. A release asset can be deleted and uploaded again under
  the same tag; the hash is what makes the pin mean something.

Listing is not a security audit, and a plugin still runs inside Genie with full
access. The pin controls **which bytes** get to do that.

## Schema (version 1)

```json
{
  "version": 1,
  "plugins": [
    {
      "owner": "github-owner",
      "repo": "Plugin_Example",
      "name": "Example Plugin",
      "assetPattern": "Plugin_Example.dll",
      "release": {
        "version": "v1.2.0",
        "sha256": "64 lower-case hex digits: the SHA-256 of the DLL in that release"
      }
    }
  ]
}
```

| Field | Required | Meaning |
|---|---|---|
| `owner`, `repo` | yes | The plugin's GitHub repository. Matching ignores case. |
| `name` | no | Display name. Defaults to `repo`. |
| `assetPattern` | no | The release asset to install. Defaults to `{repo}.dll`. `{os}` and `{arch}` are filled in as for any plugin source. |
| `release.version` | yes | The release **tag** to install, exactly as on GitHub. |
| `release.sha256` | yes | SHA-256 of that asset, 64 hex digits. |

An entry without a usable `release` (no tag, or a hash that is not 64 hex
digits) is ignored: Genie treats that plugin as not listed, because there is
nothing to hold it to. Unknown fields are ignored, so the file can carry
descriptions, tags or screenshots for a later browse screen.

To get the hash of a release asset:

```
sha256sum Plugin_Example.dll
```

```powershell
(Get-FileHash Plugin_Example.dll -Algorithm SHA256).Hash.ToLower()
```

## Moving a pin

Change `release.version` and `release.sha256` together. Genie then shows an
update for that plugin and installs the new release. A plugin removed from the
file stops updating; the copy already installed keeps loading while it still
matches the hash recorded when it was installed.
