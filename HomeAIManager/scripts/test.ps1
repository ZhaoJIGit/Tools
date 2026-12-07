$ErrorActionPreference = "Stop"

Push-Location (Join-Path $PSScriptRoot "..")
try {
    # MTP 模式下按项目执行：当前 SDK 对同一解决方案内多个 MTP 项目的握手存在缺陷。
    Write-Host "== Unit tests =="
    dotnet test --project tests/HomeAI.UnitTests/HomeAI.UnitTests.csproj
    if ($LASTEXITCODE -ne 0) {
        throw "Unit tests failed with exit code $LASTEXITCODE"
    }

    Write-Host "== Integration tests =="
    dotnet test --project tests/HomeAI.IntegrationTests/HomeAI.IntegrationTests.csproj
    if ($LASTEXITCODE -ne 0) {
        throw "Integration tests failed with exit code $LASTEXITCODE"
    }

    Write-Host "== Frontend =="
    Push-Location web
    try {
        if (-not (Test-Path node_modules)) {
            npm ci
        }

        npm run typecheck
        if ($LASTEXITCODE -ne 0) {
            throw "frontend typecheck failed"
        }

        npm run test:unit
        if ($LASTEXITCODE -ne 0) {
            throw "frontend tests failed"
        }
    }
    finally {
        Pop-Location
    }

    Write-Host "All tests passed."
}
finally {
    Pop-Location
}
