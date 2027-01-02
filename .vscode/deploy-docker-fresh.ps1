# OmniCard - delete the OmniCard on a Linux Docker server, with ALL its data, and install a fresh one.
# For testing. Run via the "Publish to Docker Server (fresh install)" VS Code task.
#
# The same as deploy-docker.ps1, which does the work: it shows what will be deleted and asks first.

& (Join-Path $PSScriptRoot 'deploy-docker.ps1') -Fresh
exit $LASTEXITCODE
