using System.Diagnostics;
using System.Text;
using System.Text.Json;
using DairyFarm.Api.Dtos;

namespace DairyFarm.Api.Services;

public record OcrExtractionResult(string RawJson, string Message, ParsedMilkStatementDto? Parsed = null);

public interface IStatementOcrService
{
    Task<OcrExtractionResult> ExtractAsync(
        string absoluteFilePath,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken);
}

/// <summary>
/// Extracts text and structured 10-day milk statement fields using built-in Windows OCR
/// (Windows.Media.Ocr + Windows.Data.Pdf) on Windows, with Tesseract CLI fallback.
/// </summary>
public sealed class SmartStatementOcrService(IConfiguration configuration) : IStatementOcrService
{
    private sealed record WinOcrPayload(
        double ImageWidth,
        double ImageHeight,
        double? TextAngle,
        List<WinOcrWord>? Words);

    private sealed record WinOcrWord(string Text, double X, double Y, double Width, double Height);

    public async Task<OcrExtractionResult> ExtractAsync(
        string absoluteFilePath,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken ct)
    {
        if (!File.Exists(absoluteFilePath))
            throw new InvalidOperationException("अपलोड केलेली फाईल सर्व्हरवर सापडली नाही.");

        if (OperatingSystem.IsWindows() &&
            !string.Equals(configuration["Ocr:Provider"], "Tesseract", StringComparison.OrdinalIgnoreCase))
        {
            return await ExtractWithWindowsOcrAsync(absoluteFilePath, startDate, endDate, ct);
        }

        return await ExtractWithTesseractAsync(absoluteFilePath, startDate, endDate, ct);
    }

    private static async Task<OcrExtractionResult> ExtractWithWindowsOcrAsync(
        string absoluteFilePath,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken ct)
    {
        var ext = Path.GetExtension(absoluteFilePath).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".bmp" or ".tif" or ".tiff" or ".webp" or ".pdf"))
            throw new InvalidOperationException("फक्त JPG, PNG, WEBP किंवा PDF फाईल स्वीकारली जाते.");

        var tempDir = Path.Combine(Path.GetTempPath(), "dairy-win-ocr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var scriptPath = Path.Combine(tempDir, "run-ocr.ps1");
            await File.WriteAllTextAsync(scriptPath, WindowsOcrScript, Encoding.UTF8, ct);

            var psi = new ProcessStartInfo("powershell.exe")
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(scriptPath);
            psi.ArgumentList.Add(absoluteFilePath);

            using var process = Process.Start(psi)
                ?? throw new InvalidOperationException("Windows OCR प्रक्रिया सुरू करता आली नाही.");
            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            var stdout = (await stdoutTask).Trim();
            var stderr = (await stderrTask).Trim();
            if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
            {
                var errDetail = string.IsNullOrWhiteSpace(stderr) ? "अज्ञात OCR त्रुटी." : stderr;
                throw new InvalidOperationException($"OCR वाचताना त्रुटी आली: {errDetail}");
            }

            var pages = JsonSerializer.Deserialize<List<WinOcrPayload>>(
                stdout,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];

            if (pages.Count == 0 || pages.All(p => p.Words is null || p.Words.Count == 0))
                throw new InvalidOperationException("फोटो/PDF मधून कोणताही मजकूर वाचता आला नाही. कृपया स्पष्ट व थेट फोटो अपलोड करा.");

            // Prefer the page with the most detected words for tabular extraction (typically page 1).
            var bestPage = pages.OrderByDescending(p => p.Words?.Count ?? 0).First();
            var words = (bestPage.Words ?? [])
                .Select(w => new OcrWord(w.Text, w.X, w.Y, w.Width, w.Height))
                .ToList();

            var (parsed, readableText) = ChairmanStatementParser.Parse(
                words,
                bestPage.ImageWidth,
                bestPage.ImageHeight,
                startDate,
                endDate);

            var rawJson = JsonSerializer.Serialize(new
            {
                extractedText = readableText,
                pages = pages.Count,
                wordsDetected = words.Count,
                requiresManualReview = true,
                parsed
            });

            var msg = parsed.FilledCells > 0
                ? $"फोटोवरून {parsed.FilledCells}/{parsed.TotalCells} आकडे वाचून रकान्यांमध्ये भरले आहेत. कृपया जतन करण्यापूर्वी मूळ कागदाशी तपासा."
                : "मजकूर वाचला आहे, परंतु तक्त्यातील आकडे स्पष्ट जुळले नाहीत. कृपया आकडे हाताने तपासा.";

            return new OcrExtractionResult(rawJson, msg, parsed);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private async Task<OcrExtractionResult> ExtractWithTesseractAsync(
        string absoluteFilePath,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken ct)
    {
        var tess = configuration["Ocr:TesseractPath"] ?? "tesseract";
        var pdfToPpm = configuration["Ocr:PdfToPpmPath"] ?? "pdftoppm";
        var language = configuration["Ocr:Languages"] ?? "eng+mar";
        var ext = Path.GetExtension(absoluteFilePath).ToLowerInvariant();
        var images = new List<string>();
        var temp = Path.Combine(Path.GetTempPath(), "dairy-ocr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            if (ext == ".pdf")
            {
                var prefix = Path.Combine(temp, "page");
                await RunAsync(pdfToPpm, ["-png", absoluteFilePath, prefix], ct);
                images.AddRange(Directory.GetFiles(temp, "page-*.png").OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                if (images.Count == 0)
                    throw new InvalidOperationException("PDF मधून पानांची प्रतिमा तयार झाली नाही. pdftoppm स्थापित आहे का तपासा.");
            }
            else if (ext is ".png" or ".jpg" or ".jpeg" or ".tif" or ".tiff" or ".bmp" or ".webp")
            {
                images.Add(absoluteFilePath);
            }
            else
            {
                throw new InvalidOperationException("फक्त JPG, PNG, WEBP किंवा PDF फाईल स्वीकारली जाते.");
            }

            var pages = new List<string>();
            foreach (var image in images)
            {
                var output = Path.Combine(temp, "text-" + pages.Count);
                await RunAsync(tess, [image, output, "-l", language, "--psm", "6"], ct);
                var textFile = output + ".txt";
                pages.Add(File.Exists(textFile) ? await File.ReadAllTextAsync(textFile, ct) : "");
            }

            var combined = string.Join("\n\n--- पुढील पान ---\n\n", pages);
            if (string.IsNullOrWhiteSpace(combined))
                throw new InvalidOperationException("OCR मधून मजकूर वाचता आला नाही. स्पष्ट फोटो अपलोड करा.");

            var emptyParsed = new ParsedMilkStatementDto
            {
                Entries = Enumerable.Range(0, Math.Max(1, endDate.DayNumber - startDate.DayNumber + 1))
                    .Select(i => new ReviewEntryDto { CollectionDate = startDate.AddDays(i) })
                    .ToList(),
                TotalCells = Math.Max(1, endDate.DayNumber - startDate.DayNumber + 1) * 10
            };

            return new OcrExtractionResult(
                JsonSerializer.Serialize(new { extractedText = combined, pages = pages.Count, requiresManualReview = true }),
                "मजकूर वाचला आहे. कृपया सर्व आकडे मूळ कागदाशी पडताळूनच जतन करा.",
                emptyParsed);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch { }
        }
    }

    private static async Task RunAsync(string file, string[] args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(file)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"कार्यक्रम सुरू करता आला नाही: {file}");
        var stderr = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        var error = await stderr;
        if (process.ExitCode != 0) throw new InvalidOperationException($"OCR कार्यक्रम त्रुटी: {error}");
    }

    private const string WindowsOcrScript = """
param([Parameter(Mandatory=$true)][string]$InputPath)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Add-Type -AssemblyName System.Runtime.WindowsRuntime
Add-Type -AssemblyName System.Drawing

$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
  $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -like 'IAsyncOperation*'
})[0]
$asTaskAction = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
  $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction'
})[0]

function Await-Op($WinRtTask, $ResultType) {
  $netTask = $asTaskGeneric.MakeGenericMethod($ResultType).Invoke($null, @($WinRtTask))
  $netTask.Wait(-1) | Out-Null
  $netTask.Result
}
function Await-Action($WinRtAction) {
  $netTask = $asTaskAction.Invoke($null, @($WinRtAction))
  $netTask.Wait(-1) | Out-Null
}

[Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime] | Out-Null
[Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType=WindowsRuntime] | Out-Null
[Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime] | Out-Null
[Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics.Imaging, ContentType=WindowsRuntime] | Out-Null
[Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime] | Out-Null
[Windows.Media.Ocr.OcrResult, Windows.Foundation, ContentType=WindowsRuntime] | Out-Null
[Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType=WindowsRuntime] | Out-Null
[Windows.Data.Pdf.PdfPageRenderOptions, Windows.Data.Pdf, ContentType=WindowsRuntime] | Out-Null

$engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
if (-not $engine) {
  $lang = New-Object Windows.Globalization.Language('en-US')
  $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($lang)
}
if (-not $engine) { throw 'Windows OCR language pack is not available.' }

function Invoke-OcrOnFile([string]$imgPath, [bool]$enhanceContrast) {
  $pathToDecode = $imgPath
  $tempPng = $null
  if ($enhanceContrast) {
    try {
      $tempPng = [System.IO.Path]::ChangeExtension([System.IO.Path]::GetTempFileName(), '.png')
      $src = New-Object System.Drawing.Bitmap($imgPath)
      $dst = New-Object System.Drawing.Bitmap($src.Width, $src.Height)
      $g = [System.Drawing.Graphics]::FromImage($dst)
      $cm = New-Object System.Drawing.Imaging.ColorMatrix -ArgumentList @(,([float[][]]@(
        @(0.45, 0.45, 0.45, 0, 0),
        @(0.88, 0.88, 0.88, 0, 0),
        @(0.17, 0.17, 0.17, 0, 0),
        @(0,    0,    0,    1, 0),
        @(-0.22,-0.22,-0.22,0, 1)
      )))
      $ia = New-Object System.Drawing.Imaging.ImageAttributes
      $ia.SetColorMatrix($cm)
      $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, 0, $src.Width, $src.Height)), 0, 0, $src.Width, $src.Height, [System.Drawing.GraphicsUnit]::Pixel, $ia)
      $g.Dispose(); $src.Dispose()
      $dst.Save($tempPng, [System.Drawing.Imaging.ImageFormat]::Png)
      $dst.Dispose()
      $pathToDecode = $tempPng
    } catch {
      $pathToDecode = $imgPath
    }
  }
  try {
    $file = Await-Op ([Windows.Storage.StorageFile]::GetFileFromPathAsync($pathToDecode)) ([Windows.Storage.StorageFile])
    $stream = Await-Op ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
    try {
      $decoder = Await-Op ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
      $bitmap = Await-Op ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
      $ocrRes = Await-Op ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
      $words = New-Object System.Collections.Generic.List[object]
      foreach ($line in $ocrRes.Lines) {
        foreach ($w in $line.Words) {
          $words.Add(@{
            text = $w.Text
            x = [double]$w.BoundingRect.X
            y = [double]$w.BoundingRect.Y
            width = [double]$w.BoundingRect.Width
            height = [double]$w.BoundingRect.Height
          })
        }
      }
      $angleVal = if ($null -ne $ocrRes.TextAngle) { [double]$ocrRes.TextAngle } else { $null }
      return @{
        imageWidth = [double]$bitmap.PixelWidth
        imageHeight = [double]$bitmap.PixelHeight
        textAngle = $angleVal
        words = $words.ToArray()
      }
    } finally {
      $stream.Dispose()
    }
  } finally {
    if ($tempPng -and (Test-Path $tempPng)) { Remove-Item $tempPng -ErrorAction SilentlyContinue }
  }
}

$pagesOut = New-Object System.Collections.Generic.List[object]
$ext = [System.IO.Path]::GetExtension($InputPath).ToLowerInvariant()
if ($ext -eq '.pdf') {
  $pdfFile = Await-Op ([Windows.Storage.StorageFile]::GetFileFromPathAsync($InputPath)) ([Windows.Storage.StorageFile])
  $pdfDoc = Await-Op ([Windows.Data.Pdf.PdfDocument]::LoadFromFileAsync($pdfFile)) ([Windows.Data.Pdf.PdfDocument])
  for ($i = 0; $i -lt $pdfDoc.PageCount; $i++) {
    $page = $pdfDoc.GetPage([uint32]$i)
    $mem = New-Object Windows.Storage.Streams.InMemoryRandomAccessStream
    try {
      $opts = New-Object Windows.Data.Pdf.PdfPageRenderOptions
      $opts.DestinationWidth = [uint32]([Math]::Min(4000, [Math]::Max(1800, [int]($page.Size.Width * 2.5))))
      Await-Action ($page.RenderToStreamAsync($mem, $opts))
      $mem.Seek(0)
      $tmpPage = [System.IO.Path]::ChangeExtension([System.IO.Path]::GetTempFileName(), '.png')
      try {
        $reader = New-Object Windows.Storage.Streams.DataReader($mem.GetInputStreamAt(0))
        $bytes = New-Object byte[] $mem.Size
        [void](Await-Op ($reader.LoadAsync([uint32]$mem.Size)) ([uint32]))
        $reader.ReadBytes($bytes)
        [System.IO.File]::WriteAllBytes($tmpPage, $bytes)
        $pagesOut.Add((Invoke-OcrOnFile $tmpPage $true))
      } finally {
        if (Test-Path $tmpPage) { Remove-Item $tmpPage -ErrorAction SilentlyContinue }
      }
    } finally {
      $mem.Dispose()
      $page.Dispose()
    }
  }
} else {
  $pagesOut.Add((Invoke-OcrOnFile $InputPath $true))
}

ConvertTo-Json -InputObject $pagesOut.ToArray() -Depth 5 -Compress
""";
}
