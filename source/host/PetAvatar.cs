using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

// ============================================================================
// Wave 2b · w2-pet-win · PetAvatar.cs
// 桌宠头像解码静态工具：内置 Moon.png、自定义 base64 解码、magic 校验、EXIF 方向、
// 256 圆形裁剪。迁移自基线 App.cs:1557–1723 的头像段；本类只负责图像，持久化由
// PetWindow 写回 Store meta。全局命名空间，C# 7.0，net48 BCL。
// ============================================================================

/// <summary>头像解码 / 裁剪 / 校验静态工具。</summary>
public static class PetAvatar
{
    /// <summary>圆形裁剪边长（px）。</summary>
    public const int AvatarSize = 256;
    /// <summary>解码字节上限（4MB）。</summary>
    public const long MaxBytes = 4L * 1024 * 1024;
    /// <summary>单边分辨率上限（4096）。</summary>
    public const int MaxDimension = 4096;

    /// <summary>加载内置默认头像（资源 Moon.png；资源缺失时回落为纯色圆月位图）。</summary>
    public static Image LoadDefault()
    {
        var bmp = new Bitmap(AvatarSize, AvatarSize, PixelFormat.Format32bppArgb);
        try
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Moon.png"))
            {
                if (s != null)
                {
                    using (Bitmap raw = new Bitmap(s))
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);
                        g.DrawImage(raw, 0, 0, AvatarSize, AvatarSize);
                    }
                }
                else
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    using (SolidBrush moon = new SolidBrush(Color.FromArgb(180, 161, 255)))
                    {
                        g.Clear(Color.Transparent);
                        g.FillEllipse(moon, AvatarSize * 0.18f, AvatarSize * 0.16f, AvatarSize * 0.64f, AvatarSize * 0.64f);
                    }
                }
            }
        }
        catch
        {
            // 资源读取失败时保持透明位图，渲染层另有兜底月亮绘制。
        }
        return bmp;
    }

    /// <summary>从 meta 原始 base64（无 data URL 前缀也可）加载自定义头像；失败返回 null。</summary>
    public static Image LoadCustomFromMeta(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        string error;
        Image img = LoadFromBase64(raw, out error);
        return img;
    }

    /// <summary>
    /// 解码、校验并圆形裁剪自定义头像。<paramref name="dataUrl"/> 可带 <c>data:…;</c> 前缀；
    /// 成功返回 256 圆形裁剪位图，失败返回 null 并在 <paramref name="error"/> 给出原因。
    /// </summary>
    public static Image LoadFromBase64(string dataUrl, out string error)
    {
        error = "";
        string b64 = dataUrl ?? "";
        int comma = b64.IndexOf(',');
        if (comma >= 0) b64 = b64.Substring(comma + 1);

        byte[] bytes;
        try { bytes = Convert.FromBase64String(b64); }
        catch { error = "图片数据无法解析，请选择 PNG / JPG / GIF 图片"; return null; }
        if (bytes.Length == 0) { error = "图片内容为空"; return null; }
        if (bytes.Length > MaxBytes) { error = "图片超过 4MB，请压缩后再选择"; return null; }
        if (!IsAllowedAvatarMagic(bytes)) { error = "仅支持 PNG / JPG / GIF / WebP 图片"; return null; }

        Bitmap avatar = null;
        try
        {
            using (var ms = new MemoryStream(bytes))
            using (var img = Image.FromStream(ms, false, false))
            {
                if (img.Width > MaxDimension || img.Height > MaxDimension)
                {
                    error = "图片分辨率过大（上限 4096×4096）";
                    return null;
                }
                using (Image oriented = ApplyExifOrientation(img))
                    avatar = CircularAvatar(oriented, AvatarSize);
            }
        }
        catch (Exception ex)
        {
            error = "无法识别的图片格式（WebP 请先转换为 PNG / JPG）：" + ex.Message;
            if (avatar != null) avatar.Dispose();
            return null;
        }
        return avatar;
    }

    /// <summary>Magic-number 白名单（PNG / JPG / GIF / WebP），与前端头像选择器一致。</summary>
    public static bool IsAllowedAvatarMagic(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 12) return false;
        // PNG: 89 50 4E 47
        if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return true;
        // JPEG: FF D8 FF
        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return true;
        // GIF: 47 49 46 38
        if (bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38) return true;
        // WebP: RIFF .... WEBP
        if (bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
            && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50) return true;
        return false;
    }

    /// <summary>按 EXIF Orientation 旋转/翻转图片；无标签原样返回。</summary>
    public static Image ApplyExifOrientation(Image img)
    {
        const int OrientationTag = 274;
        if (Array.IndexOf(img.PropertyIdList, OrientationTag) < 0) return img;
        int orient = img.GetPropertyItem(OrientationTag).Value[0];
        RotateFlipType flip;
        bool swap;
        switch (orient)
        {
            case 2: flip = RotateFlipType.RotateNoneFlipX; swap = false; break;
            case 3: flip = RotateFlipType.Rotate180FlipNone; swap = false; break;
            case 4: flip = RotateFlipType.RotateNoneFlipY; swap = false; break;
            case 5: flip = RotateFlipType.Rotate90FlipX; swap = true; break;
            case 6: flip = RotateFlipType.Rotate90FlipNone; swap = true; break;
            case 7: flip = RotateFlipType.Rotate270FlipX; swap = true; break;
            case 8: flip = RotateFlipType.Rotate270FlipNone; swap = true; break;
            default: return img;
        }
        int w = swap ? img.Height : img.Width;
        int h = swap ? img.Width : img.Height;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.DrawImage(img, 0, 0, img.Width, img.Height);
        }
        bmp.RotateFlip(flip);
        return bmp;
    }

    /// <summary>居中裁成圆形并描薰衣草细边；源图不放缩变形，按长边 cover。</summary>
    public static Bitmap CircularAvatar(Image src, int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.Transparent);
            float scale = Math.Max((float)size / Math.Max(1, src.Width), (float)size / Math.Max(1, src.Height));
            int w = (int)(src.Width * scale), h = (int)(src.Height * scale);
            int x = (size - w) / 2, y = (size - h) / 2;
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(0, 0, size, size);
                g.SetClip(clip);
                g.DrawImage(src, x, y, w, h);
                g.ResetClip();
            }
            using (Pen ring = new Pen(Color.FromArgb(210, 180, 161, 255), 2.2f))
                g.DrawEllipse(ring, 1, 1, size - 2, size - 2);
        }
        return bmp;
    }
}
