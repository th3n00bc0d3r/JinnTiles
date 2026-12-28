# Draws the app icon and writes src/JinnTiles/Assets/jinn-tiles.ico.
Add-Type -AssemblyName System.Drawing
function New-RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath; $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); , $p
}
$images = foreach ($s in 16, 20, 24, 32, 48, 64, 256) {
    $b = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
    $u = $s / 48.0
    $back = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#171920'))
    $g.FillPath($back, (New-RoundRect 0 0 ($s - 0.5) ($s - 0.5) (12 * $u)))
    $ember = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.RectangleF 0, 0, $s, $s), ([System.Drawing.ColorTranslator]::FromHtml('#FFC06A')), ([System.Drawing.ColorTranslator]::FromHtml('#FF7A33')), 60
    $light = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#F2F3F6'))
    $muted = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#A6ACBA'))
    $g.FillPath($ember, (New-RoundRect (9 * $u) (9 * $u) (13.5 * $u) (30 * $u) (3 * $u)))
    $g.FillPath($light, (New-RoundRect (25.5 * $u) (9 * $u) (13.5 * $u) (13.5 * $u) (3 * $u)))
    $g.FillPath($muted, (New-RoundRect (25.5 * $u) (25.5 * $u) (13.5 * $u) (13.5 * $u) (3 * $u)))
    $g.Dispose(); $m = New-Object System.IO.MemoryStream; $b.Save($m, 'Png'); $b.Dispose()
    [pscustomobject]@{ Size = $s; Data = $m.ToArray() }
}
$out = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $w.Write([byte]($i.Size % 256)); $w.Write([byte]($i.Size % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$i.Data.Length); $w.Write([uint32]$offset); $offset += $i.Data.Length
}
foreach ($i in $images) { $w.Write($i.Data) }
[System.IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\src\JinnTiles\Assets\jinn-tiles.ico'), $out.ToArray())
