using ImageMagick;
using Microsoft.AspNetCore.Mvc;

[Route("api/[controller]")]
[ApiController]
public class PdfController : ControllerBase
{
    // 簡單的進度存儲 (Key: TaskID, Value: 進度百分比)
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _progressDb = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _resultDb = new();

    [HttpGet("status/{taskId}")]
    public IActionResult GetStatus(string taskId)
    {
        if (_resultDb.TryGetValue(taskId, out var result))
        {
            return Ok(new { Done = true, Result = result });
        }
        if (_progressDb.TryGetValue(taskId, out var progress))
        {
            return Ok(new { Done = false, Progress = progress });
        }
        return NotFound("找不到該任務");
    }

    [HttpPost("analyze-color")]
    [DisableRequestSizeLimit]
    public IActionResult AnalyzeColor(IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest("請上傳檔案");

        var colorPages = new List<int>();
        int totalPages = 0;

        try
        {
            // 1. 先獲取總頁數 (修正後：直接使用類別名稱呼叫)
            using (var infoStream = file.OpenReadStream())
            {
                var frames = MagickImageInfo.ReadCollection(infoStream);
                totalPages = frames.Count();
            }

            // 2. 逐頁處理
            for (int i = 0; i < totalPages; i++)
            {
                using (var pageStream = file.OpenReadStream())
                {
                    var settings = new MagickReadSettings
                    {
                        FrameIndex = (uint)i, // 修正後：強制轉型為 uint
                        FrameCount = 1,
                        Density = new Density(20)
                    };

                    using (var images = new MagickImageCollection())
                    {
                        images.Read(pageStream, settings);
                        // 注意：因為我們每次只讀一頁，所以集合中永遠只有一張圖，索引是 0
                        var page = images[0];

                        if (IsPageColor(page, threshold: 20))
                        {
                            colorPages.Add(i + 1);
                        }
                    }
                }
                // 在 Visual Studio 的 "輸出" 視窗可以看到進度
                System.Diagnostics.Debug.WriteLine($"正在處理第 {i + 1} / {totalPages} 頁...");
            }

            return Ok(new
            {
                TotalPages = totalPages,
                ColorPagesCount = colorPages.Count,
                RawList = string.Join(",", colorPages),
                FormattedList = FormatPageNumbers(colorPages)
            });
        }
        catch (Exception ex)
        {
            return BadRequest($"分析失敗: {ex.Message}");
        }
    }

    // 像素判定演算法：判斷是否非黑白灰
    private bool IsPageColor(IMagickImage<byte> image, int threshold)
    {
        image.Resize(40, 40); // 縮小尺寸

        using (var pixels = image.GetPixels())
        {
            // 將 uint 轉換成 int，以符合迴圈中的比較型別
            int width = (int)image.Width;
            int height = (int)image.Height;

            // 使用跳躍式掃描 (Step = 2)，大幅減少掃描點數
            for (int y = 0; y < height; y += 2)
            {
                for (int x = 0; x < width; x += 2)
                {
                    // 這裡使用 GetPixel(x, y) 獲取特定坐標的像素
                    var pixel = pixels.GetPixel(x, y);
                    var color = pixel.ToColor();
                    if (color == null) continue;

                    // 判斷是否為彩色
                    int max = Math.Max(color.R, Math.Max(color.G, color.B));
                    int min = Math.Min(color.R, Math.Min(color.G, color.B));

                    if (max - min > threshold)
                    {
                        return true; // 只要發現一個點有顏色，立刻收工，這頁就是彩色的
                    }
                }
            }
        }
        return false;
    }

    // 連續頁碼縮寫邏輯 (格式 2)
    private string FormatPageNumbers(List<int> pages)
    {
        if (pages == null || !pages.Any()) return "";
        var segments = new List<string>();
        int start = pages[0], end = pages[0];

        for (int i = 1; i <= pages.Count; i++)
        {
            if (i < pages.Count && pages[i] == end + 1)
            {
                end = pages[i];
            }
            else
            {
                segments.Add(start == end ? $"{start}" : $"{start}-{end}");
                if (i < pages.Count) start = end = pages[i];
            }
        }
        return string.Join(",", segments);
    }
}