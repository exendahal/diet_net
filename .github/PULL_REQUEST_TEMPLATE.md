<!--
  Thanks for contributing to DietNet!
  Please fill out the sections below so your change can be reviewed quickly.
-->

## Description

<!-- What does this PR change and why? -->

## Related issue

<!-- e.g. Closes #123 -->

## Type of change

- [ ] Bug fix (non-breaking change that fixes an issue)
- [ ] New feature (non-breaking change that adds functionality)
- [ ] Breaking change (fix or feature that changes existing behavior)
- [ ] Documentation only

## Checklist

- [ ] `dotnet build src/DietNet/DietNet.csproj -c Release` succeeds with no new warnings
- [ ] Ran the app and verified the change on at least one platform (Windows / macOS / Linux)
- [ ] UI still fits and renders correctly in both light and dark themes
- [ ] No destructive filesystem calls under the dotnet root — all cleanup still goes through the official `dotnet` CLI
- [ ] Updated the README / docs where needed
- [ ] Platform-specific code stays behind a service interface (no per-OS UI forks)
