# Contributing

Authors and reviewers read the [RiseOn rules](https://github.com/riseongamestudio/upm/blob/aaf247b2f062e299945a67000425bd593d700074/CONTRIBUTING.md), verify the sandbox, and record changes in CHANGELOG before release.

Maintainers use Runtime's `LocalizationApply` as the single source for action labels. Generator checks use Roslyn to read literals, including inactive branches; Markdig 0.37.0 (test dependency only) reads CommonMark in every README and CHANGELOG [Unreleased]. Run `dotnet restore Generator~/Tests/GeneratorChecks.csproj --locked-mode`, then `dotnet run --project Generator~/Tests/GeneratorChecks.csproj -c Release --no-restore` using SDK 8.0.408 through the tooling's dotnet_env helper.

Fetch complete history and tags (`git fetch --tags` for a clone with full history). Generator checks compare released version sections with the latest reachable `v<SemVer>` tag after Git checkout filters. Add new version sections for releases. A repository without a release tag prints a skip notice; CI uses `fetch-depth: 0`. Retain negative checks for literals, constants across files, inactive branches, and CommonMark structure. The mandated English translation preserves the meaning of released history; its review is recorded separately from byte identity with older translated-language tags.
