$ErrorActionPreference = "Stop"

Push-Location (Join-Path $PSScriptRoot "..")
try {
    dotnet restore HomeAIManager.sln
    dotnet build HomeAIManager.sln -c Release --no-restore

    Push-Location web
    try {
        if (-not (Test-Path node_modules)) {
            npm ci
        }

        npm run typecheck
        if ($LASTEXITCODE -ne 0) { throw "frontend typecheck failed" }

        npm run build
        if ($LASTEXITCODE -ne 0) { throw "frontend build failed" }
    }
    finally {
        Pop-Location
    }
}
finally {
    Pop-Location
}
