# Publishing & Updating BIG DOLLAR Launcher

This guide explains how to push the repository to GitHub and publish future releases (such as `v5.9.1`, `v5.9.2`, `v5.10.0`, `v6.0.0`).

---

## 1. Initial Upload to GitHub

If Git is not installed on your PC yet, install it from PowerShell:

```powershell
winget install --id Git.Git -e
```

Then initialize and push this repository:

```bash
cd "path/to/potato-launcher-5.0.9"
git init
git branch -M main
git add .
git commit -m "Release BIG DOLLAR v5.9.0"
git remote add origin https://github.com/Dollar-official/DOLLAR-Launcher.git
git push -u origin main
```

---

## 2. Publishing a New Version (e.g. `v5.9.1`)

1. Update the version in **`version.json`** (for example `"5.9.1"`).
2. Add a new section at the top of **`CHANGELOG.md`**:
   ```markdown
   ## v5.9.1

   - Describe actual changes included in this release.
   ```
3. Commit and push to `main`:
   ```bash
   git add version.json CHANGELOG.md
   git commit -m "Release v5.9.1"
   git push origin main
   ```
4. Create and push the version tag:
   ```bash
   git tag v5.9.1
   git push origin v5.9.1
   ```
5. **GitHub Actions (`.github/workflows/release.yml`) automatically:**
   - Builds `BIG DOLLAR.exe` and `BigDollarUpdater.exe`
   - Packages `BIG-DOLLAR-Portable.zip` and `BIG-DOLLAR-5.9.1-source.zip`
   - Generates `update-manifest.json` (with exact SHA-256 hash & file size) and `SHA256SUMS.txt`
   - Publishes the GitHub Release from your `CHANGELOG.md` notes

Once published, all installed `5.9.0` launchers automatically detect `5.9.1` and display **`NEW UPDATE AVAILABLE`**.

> **Pre-releases / test builds:** Tags like `v5.9.1-beta.1` are automatically marked as `prerelease` and will **not** be offered as the latest stable update to players.
