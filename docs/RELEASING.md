# Releasing

A merge to `main` that introduces a new `package.json` version runs `.github/workflows/release-package.yml`. It signs the package, creates tag `v{version}` and a GitHub Release with the signed `.tgz` attached, and OpenUPM publishes that tarball ([DECISIONS.md](DECISIONS.md) ADR-054).

## Jobs

| Job | Permissions | Does |
| --- | --- | --- |
| `prepare` | `contents: read` | Reads the version from `package.json` and decides whether to release: not on a **sign_only** run, not when tag `v{version}` exists. |
| `sign` | `contents: read` | Runs when `prepare` says release, or on **sign_only**. The only job that reads the three signing secrets. Installs the UPM CLI, signs, checks the archive, and uploads it as the `signed-package` workflow artifact. Without the secrets it warns and the release goes out unsigned (on **sign_only** it fails). |
| `release` | `contents: write` | Runs when `prepare` says release and `sign` passed. No signing secrets. Downloads `signed-package` if there is one, then creates tag `v{version}` on the pushed commit and the GitHub Release. |

The actions are pinned by commit (the tag is in a comment beside each). The UPM CLI is installed from `upm-linux-x64.zip` at `UPM_CLI_VERSION`, checked against `UPM_CLI_SHA256`; the CDN's `install.sh` is not run.

### Raising the UPM CLI version

1. Read the new version from `https://cdn.packages.unity.com/upm-cli/latest.txt`.
2. Read `https://cdn.packages.unity.com/upm-cli/releases/<version>/upm-linux-x64.zip.sha256`, and check it against your own hash of the downloaded zip (`sha256sum upm-linux-x64.zip`).
3. Set `UPM_CLI_VERSION` and `UPM_CLI_SHA256` in `.github/workflows/release-package.yml` and merge.
4. Before the next version bump merges, run the workflow with **sign_only** (step 5 below) to check that the new CLI still signs.

Raise an action the same way: resolve the new tag to a commit (`gh api repos/actions/<name>/git/ref/tags/<tag>`; if it returns a `tag` object, follow it to the commit), and replace both the commit and the comment.

## One-time setup (repo owner)

Do these in order. Step 5 must merge before the first signed version reaches `main`.

1. **Unity organization.** Use the organization that should appear as the signer. Copy its **Organization ID** from the [Unity Cloud Dashboard](https://cloud.unity.com) (**Manage organization**).
2. **Service account.** In **Manage organization → Administration → Service Accounts**, select **New**, name it (for example `projectile-system-ci`), and **Create**.
3. **Key and role.** On that account, **Add key** and copy the Key ID and Secret key (shown once). Then **Manage organization roles → Package Manager → Package Manager Package Signer**, and **Save**.
4. **GitHub secrets.** In `veerdonk/Projectile-System` → **Settings → Secrets and variables → Actions → New repository secret**, add:
   - `UPM_SERVICE_ACCOUNT_KEY_ID`
   - `UPM_SERVICE_ACCOUNT_KEY_SECRET`
   - `UPM_ORG_ID`
5. **Test signing.** **Actions → Release package → Run workflow**, tick **sign_only**. The run should pass and leave a `signed-package` artifact. Optional: add that `.tgz` to a project with **Package Manager → + → Install package from tarball** and check that the unsigned warning is gone.
6. **Switch OpenUPM.** Open a PR on [openupm/openupm](https://github.com/openupm/openupm) that edits `data/packages/com.veerdonk.projectile-system.yml` and adds:

   ```yaml
   trackingMode: githubRelease
   ```

   Wait for it to merge.
7. **Release.** Merge the version bump to `main` as usual. Check that the run says `Signed …` and that the GitHub Release has a `.tgz` asset. OpenUPM picks it up shortly after.

## Each release

Unchanged: bump `package.json`, date the `CHANGELOG.md` section, merge to `main`. Never move or delete a released tag.

## If a run fails

- The run fails in the `sign` job (**Install Unity UPM CLI** or **Sign package**): for the install step, a checksum mismatch means the zip at the pinned version changed; do not raise the checksum without checking it as above. For the sign step, check the three secrets and the signer role. Delete nothing; fix the cause and use **Re-run failed jobs**, which reruns `sign` and then `release` (the tag does not exist yet).
- The run fails in the `release` job (**Download signed archive** or **Create GitHub Release**): use **Re-run failed jobs**. It reruns `release` alone and downloads the `signed-package` artifact that `sign` already uploaded, so nothing is signed again. The tag is created by `gh release create`, the last step of `release`, so no tag exists until that step succeeds. If the artifact has expired (90 days by default), rerun all jobs instead.
- The run warns that secrets are missing: the release has no asset, and OpenUPM will not publish it. Add the secrets, run the workflow with **sign_only** on `main`, download the `signed-package` artifact, unzip it, and attach the `.tgz` to the existing release with `gh release upload v{version} <file>.tgz`. OpenUPM retries a release without an asset for up to 3 days, so do this within that window. Do not delete the tag.
