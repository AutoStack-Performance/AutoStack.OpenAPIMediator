# Publishing AutoStack.OpenAPIMediator

The [release workflow](../.github/workflows/release.yml) runs on a pushed version tag in AutoStack-Performance/AutoStack.OpenAPIMediator. Ordinary pushes and pull requests run [verification](../.github/workflows/verify.yml) without publishing. No local command in the rehearsal below pushes a tag, publishes to NuGet or creates a GitHub release.

## One-time setup by a maintainer

1. In GitHub repository settings create an [environment](https://docs.github.com/en/actions/reference/workflows-and-actions/deployments-and-environments) named `nuget`. Enable required reviewers and choose trusted maintainers. Restrict deployments to tags matching `v*`. Disable administrator bypass where available. If a second maintainer can review, enable prevention of self-review.
2. Set the **environment variable** `NUGET_USER` to the NuGet.org username used to create the trusted publishing policy. Keep this variable scoped to the environment. Do not store a permanent API key.
3. In [NuGet.org Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing), choose the intended package owner. Confirm that the publishing user has access. Create a GitHub policy with the following fields. Check that it is active before tagging.
4. Protect main and the release workflow through repository rules. Restrict creation, movement and deletion of `v*` tags to authorized maintainers. Tag-triggered jobs use the workflow in the tagged commit. Protecting the tag is important even with preflight checks.

| Policy field | Value |
| --- | --- |
| Repository owner | `AutoStack-Performance` |
| Repository | `AutoStack.OpenAPIMediator` |
| Workflow file | `release.yml` |
| Environment | `nuget` |

## Local rehearsal

Run from the root with PowerShell 7, Python 3.14 and the pinned .NET SDK. Use a fresh prerelease number for each rehearsal. The sample version below is deliberately separate from the release sequence. A local rehearsal can include uncommitted code. Only the workflow builds the actual tagged release.

```powershell
python -B tests/Release/test_release.py
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
$sha = git rev-parse HEAD
$version = '0.0.0-rc.123'
$file = "artifacts/rehearsal/AutoStack.OpenAPIMediator.$version.nupkg"
dotnet pack src/AutoStack.OpenAPIMediator.Package -c Release --no-build -o artifacts/rehearsal "-p:PackageVersion=$version" "-p:RepositoryCommit=$sha"
python -B tests/Release/check_release.py "v$version" --archive $file --commit $sha
./tests/HelloWorld/verify.ps1 -Package $file
if ((Get-FileHash $file).Hash -ne (Get-Content "$file.sha256").Split(' ')[0]) { throw 'Hash mismatch' }
```

Stop on any failed command. The clean example restores the exact archive in an isolated cache and checks a successful greeting and a rejected input over loopback HTTP.

## Release procedure

1. Review the public API and [changelog](../CHANGELOG.md). Move Unreleased changes under the chosen version and date. Merge the reviewed changes into main. Check verification for the intended commit.
2. Once authorized, create and push a single tag on that commit. Examples are `v1.0.0-rc.2` and `v1.0.0`. Preflight rejects invalid tags, commits outside main history and environments without required reviewers.
3. The release run repeats Windows and Linux verification including Native AOT, then builds one versioned Linux package. It checks the package ID, version, source commit, license, documentation and compiler assets and runs Hello World against that package. The package and SHA-256 file are uploaded together.
4. Open the release run. Review the tag, commit, verification results, package contents and digest in the pack summary. Compare the downloaded archive with `Get-FileHash` or `sha256sum`. Approve the pending **nuget** deployment only for an intended public release. Rejecting the job leaves the archive unpublished.
5. After approval the publish job verifies the digest, exchanges GitHub OIDC through [NuGet/login](https://github.com/NuGet/login) and pushes that archive. Only this job receives ID-token permission. After success a separate job with contents write permission checks the digest again and creates a [GitHub release](https://cli.github.com/manual/gh_release_create) with generated notes, the package and checksum. Alpha, beta and RC versions are marked as prereleases.
6. Verify the public NuGet version and GitHub attachments. Install the published version in a clean project. The checksum describes the workflow archive before NuGet repository signing.

## Recovery

If preflight fails, fix configuration before retrying. If the package is wrong, reject publication and create a new version from corrected source. Never move a published tag. For a timeout during push, check NuGet for the exact ID and version before retrying. The workflow deliberately fails on duplicates. If only GitHub release creation failed after a successful push, retry only the failed job using the retained artifact. If a release already exists, reconcile its attachments with the verified artifact. Do not repack or push again.
