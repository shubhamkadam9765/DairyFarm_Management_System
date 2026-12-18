$ErrorActionPreference = 'Stop'
Write-Host 'दुग्ध व्यवसाय व्यवस्थापन सुरू करत आहे...' -ForegroundColor Green
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw '.NET 8 SDK स्थापित करा.' }
if (-not (Get-Command node -ErrorAction SilentlyContinue)) { throw 'Node.js स्थापित करा.' }
if (-not (Get-Command npm -ErrorAction SilentlyContinue)) { throw 'npm उपलब्ध नाही.' }
if (-not (Get-Command tesseract -ErrorAction SilentlyContinue)) { Write-Warning 'Tesseract PATH मध्ये नाही. OCR चालणार नाही, आधी Tesseract स्थापित करा.' }
if (-not (Get-Command pdftoppm -ErrorAction SilentlyContinue)) { Write-Warning 'pdftoppm PATH मध्ये नाही. PDF OCR चालणार नाही; फोटो OCR चालू शकतो.' }
Start-Process powershell -ArgumentList '-NoExit','-Command',"Set-Location '$PSScriptRoot\src\DairyFarm.Api'; dotnet restore; dotnet run"
Start-Process powershell -ArgumentList '-NoExit','-Command',"Set-Location '$PSScriptRoot\frontend'; npm install; npm start"
Write-Host 'दोन्ही टर्मिनल सुरू केले. ब्राउझरमध्ये http://localhost:4200 उघडा.' -ForegroundColor Green
