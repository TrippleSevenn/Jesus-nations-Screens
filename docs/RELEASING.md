# Releasing Jesus Nations Screens

This page covers how to put out a new version for Macs and PCs, and how to set up signing.

Signing puts your name on the apps. Without it, Macs refuse to open the app ("can't be opened because Apple cannot
check it"), and Windows shows a blue SmartScreen warning ("Windows protected your PC"). Everything else works the same
signed or not, so you can release unsigned builds to test with while signing is being set up.

## What you need to buy or sign up for

| For | What | Cost | Where |
|---|---|---|---|
| Mac | Apple Developer Program membership | 99 USD a year. Nonprofits (a church) can ask Apple to waive it. | developer.apple.com/programs |
| Windows | A code-signing certificate. The easy way is Microsoft's **Artifact Signing** (it used to be called Trusted Signing). | A monthly fee (Basic tier). See Microsoft's pricing page. | azure.microsoft.com/pricing/details/artifact-signing |

For Windows, another option is a certificate from a company such as DigiCert, Sectigo or SSL.com. These now come on a
USB key or in that company's cloud, not as a file, so they are harder to use from GitHub. Artifact Signing is
built for this. Microsoft checks who you are first (the church's legal name and documents, or your own ID), and
only some countries and kinds of organisation can sign up. The sign-up page says whether you can.

Billing for Artifact Signing starts as soon as you create the account. Apple's fee is paid once a year.

## Setting up Mac signing (once)

1. Join the Apple Developer Program, as yourself or as the church. A church needs a D-U-N-S number, which Apple
   helps you get for free. Use the church's account if you want "Jesus Nations" as the name people see.
2. On a Mac, open **Xcode**, then Settings, Accounts. Add the Apple ID, choose the team, click **Manage
   Certificates**, and add a **Developer ID Application** certificate.
3. Open **Keychain Access**. Find "Developer ID Application: …", right-click it, choose **Export**, and save it as a
   `.p12` file with a strong password.
4. At account.apple.com, open Sign-In and Security, then **App-Specific Passwords**, and make one named "Notarize".
5. Find your **Team ID**: developer.apple.com/account, Membership details. It is 10 letters and numbers.
6. Turn the `.p12` into text. In Terminal, run:

   ```bash
   base64 -i ~/Desktop/certificate.p12 | pbcopy
   ```

   The text is now copied, ready to paste.
7. On GitHub, open the repository, then Settings, Secrets and variables, Actions, and click **New repository
   secret** for each of these:

   | Secret | What to put in it |
   |---|---|
   | `MAC_CERT_P12_BASE64` | the text from step 6 |
   | `MAC_CERT_PASSWORD` | the `.p12` password from step 3 |
   | `APPLE_ID` | the Apple ID email |
   | `APPLE_APP_PASSWORD` | the app-specific password from step 4 |
   | `APPLE_TEAM_ID` | the Team ID from step 5 |

Then delete the `.p12` from the Desktop. Keychain Access keeps the certificate.

## Setting up Windows signing (once)

**With Artifact Signing (recommended):**

1. Make a free Azure account at azure.microsoft.com, with a subscription that can be billed.
2. In the Azure portal, create an **Artifact Signing account**. Note its name and its region, for example East US.
3. In that account, open **Identity validation**. Choose **Public** (for an organisation, or for an individual where
   offered) and send what it asks for. Approval can take a few days.
4. Once you are approved, create a **Certificate profile** of type **Public Trust**, and note its name.
5. In Microsoft Entra ID, open App registrations, then **New registration**, named for example
   "jns-release-signing".
   - Note its **Application (client) ID** and **Directory (tenant) ID**.
   - Under Certificates & secrets, make a **client secret** and copy its value.
6. Back on the Artifact Signing account, open Access control (IAM), then **Add role assignment**. Give the
   app from step 5 the **Artifact Signing Certificate Profile Signer** role.
7. Add these GitHub secrets:

   | Secret | What to put in it |
   |---|---|
   | `AZURE_TENANT_ID` | Directory (tenant) ID |
   | `AZURE_CLIENT_ID` | Application (client) ID |
   | `AZURE_CLIENT_SECRET` | the client secret value |
   | `AZURE_SIGNING_ENDPOINT` | the endpoint for the account's region, shown on the account's Overview page (East US is `https://eus.codesigning.azure.net/`) |
   | `AZURE_SIGNING_ACCOUNT` | the Artifact Signing account name |
   | `AZURE_SIGNING_PROFILE` | the certificate profile name |

**With a `.pfx` certificate file instead**, if you have one that can be exported, add these secrets:

| Secret | What to put in it |
|---|---|
| `WINDOWS_SIGN_PFX_BASE64` | the `.pfx` as text: `base64 -i cert.pfx` on a Mac, or `[Convert]::ToBase64String([IO.File]::ReadAllBytes("cert.pfx"))` in PowerShell |
| `WINDOWS_SIGN_PFX_PASSWORD` | its password |

On your own PC, `windows/installer/sign.ps1` can also sign with a certificate from a USB key, using
`WINDOWS_SIGN_THUMBPRINT`.

A new certificate can still get SmartScreen warnings for a short while, until enough people have downloaded the
signed app. That is normal, and it fades on its own.

## Putting out a version

1. Pick the new version number, for example `0.3.0`, and set it in all three places:
   - `Resources/Info.plist`: `CFBundleShortVersionString`
   - `Connector/manifest.json`: `version`
   - `windows/Directory.Build.props`: `Version`

   `Tools/check_versions.sh` checks they match, and CI runs it too.
2. In `CHANGELOG.md`, move the Unreleased notes under a heading for the new version.
3. Commit, then tag and push the tag:

   ```bash
   git tag v0.3.0
   ```

   ```bash
   git push origin v0.3.0
   ```

   Or open the Actions tab, choose **Release**, then **Run workflow**.
4. The **Release** workflow tests and builds both apps. It signs each one whose secrets are set up, and makes a
   **draft** release on GitHub with these files:
   - `Jesus-Nations-Screens-<version>-macOS.zip`: for every Mac on macOS 14 or later, Intel and Apple silicon.
     If it is not signed, the name ends in `-unsigned`.
   - `Jesus-Nations-Screens-<version>-Windows-x64-Setup.exe`: the installer for most PCs.
   - `Jesus-Nations-Screens-<version>-Windows-arm64-Setup.exe`: for Arm PCs, such as Snapdragon laptops.
   - A zip for each kind of PC, for computers where you can't install software. Unzip it anywhere and run
     `JesusNationsScreens.exe`.
5. Open the draft under Releases. Download the files and try them on a Mac and a PC, then press **Publish release**.

The workflow's summary warns about anything it left unsigned.

## Building a release by hand

- Mac, signed: run `IDENTITY="Developer ID Application: …" PROFILE=<notary profile> Tools/build_release.sh`.
  Make the profile once with `xcrun notarytool store-credentials`.
- Windows: run `pwsh windows/installer/build.ps1`. It needs the .NET 8 SDK and Inno Setup 6.3 or later, and it
  writes the installers and zips to `out/`. It signs when the `WINDOWS_SIGN_*` variables above are set.

## What the installers do

- The Windows installer puts the app and its Claude connector in Program Files, or in your own user folder
  if you can't install for everyone. It adds a Start menu entry and offers a desktop icon.
- Installing a new version over an old one keeps settings. Uninstalling removes the app.
- The library (Documents\Jesus Nations Screens on a PC, Documents/Jesus Nations Screens on a Mac) is never touched
  by installing, updating or uninstalling.
