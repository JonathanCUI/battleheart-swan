# Typeset the two short Unity UI labels. The third page uses its original caption.
# Run in PowerShell on Windows. The APK only needs the imported atlas.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$atlas = [Drawing.Bitmap]::new(1728,256)
$canvas = [Drawing.Graphics]::FromImage($atlas)
$canvas.SmoothingMode = 'AntiAlias'
$font = [Drawing.FontFamily]::new('Microsoft YaHei')
$ink = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(249,255,239))
$mint = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(145,255,210))
$gold = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255,228,153))
$shadow = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(145,2,17,16))

function Write-GuideLabel($y, $size, $runs) {
    $n = ($runs | ForEach-Object { $_[0].Length } | Measure-Object -Sum).Sum
    if ($n * $size -gt 1540) { throw "Caption too wide at row $y" }
    $x = (1728 - $size * $n) / 2
    foreach ($run in $runs) {
        $label, $color = $run
        $path = [Drawing.Drawing2D.GraphicsPath]::new()
        $path.AddString($label,$font,1,$size,[Drawing.PointF]::Empty,[Drawing.StringFormat]::GenericTypographic)
        $matrix = [Drawing.Drawing2D.Matrix]::new()
        $matrix.Translate($x,($y - $size * .64))
        $path.Transform($matrix)
        $canvas.TranslateTransform(0,3)
        $canvas.FillPath($shadow,$path)
        $canvas.ResetTransform()
        $canvas.FillPath($color,$path)
        $x += $label.Length * $size
        $matrix.Dispose()
        $path.Dispose()
    }
}

try {
    # Opaque under the old lettering, feathered into the dark green panel at the edges.
    $bg = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0),[Drawing.Point]::new(1728,0),
        [Drawing.Color]::FromArgb(9,43,38),[Drawing.Color]::FromArgb(9,43,38))
    $blend = [Drawing.Drawing2D.ColorBlend]::new(5)
    $blend.Positions = [single[]]@(0,.19,.5,.81,1)
    $blend.Colors = [Drawing.Color[]]@([Drawing.Color]::FromArgb(8,38,34),[Drawing.Color]::FromArgb(12,49,43),
        [Drawing.Color]::FromArgb(16,60,52),[Drawing.Color]::FromArgb(12,49,43),[Drawing.Color]::FromArgb(8,38,34))
    $bg.InterpolationColors = $blend
    $canvas.FillRectangle($bg,0,0,1728,256)
    $bg.Dispose()
    Write-GuideLabel 34 55 @( @('近处直接',$ink), @('捏住英雄',$mint), @('拖动，远处',$ink), @('看向英雄',$mint), @('后捏合拖动',$ink) )
    Write-GuideLabel 94 49 @( @('英雄脚下会出现',$ink), @('引导线',$gold), @('，对准目标后松手',$ink) )
    Write-GuideLabel 190 54 @( @('用食指',$ink), @('轻点',$mint), @('英雄头顶的',$ink), @('技能图标',$gold), @('，或',$ink), @('看向图标',$mint), @('后隔空捏合施放',$ink) )
    $canvas.Flush()
    for ($x=0; $x -lt 1728; $x++) {
        $fadeX = [Math]::Min(1.0,[Math]::Min($x,1727-$x)/94.0)
        for ($y=0; $y -lt 256; $y++) {
            $row = $y % 128
            $fadeY = if ($y -lt 128) {
                [Math]::Min(1.0,[Math]::Min($row,127-$row)/12.0)
            } else {
                # Keep the top of the illustrated shield clear.
                [Math]::Max(0.0,[Math]::Min(1.0,[Math]::Min($row-8,110-$row)/14.0))
            }
            if ($fadeX * $fadeY -lt 1) {
                $atlas.SetPixel($x,$y,[Drawing.Color]::FromArgb([int](255*$fadeX*$fadeY),$atlas.GetPixel($x,$y)))
            }
        }
    }
    $target = Join-Path $PSScriptRoot '../Assets/Resources/CampGuide/Captions.png'
    $atlas.Save($target,[Drawing.Imaging.ImageFormat]::Png)
} finally {
    foreach ($object in @($font,$canvas,$atlas,$ink,$mint,$gold,$shadow)) { $object.Dispose() }
}
