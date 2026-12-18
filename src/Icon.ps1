# Generate the multi-resolution Windows icon used by the executable.
Add-Type -AssemblyName System.Drawing
$stream = [System.IO.File]::Create((Join-Path $PSScriptRoot 'CodePack.ico'))
$writer = [System.IO.BinaryWriter]::new($stream)
try {
    $sizes = @(16,24,32,48,64,128,256)
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Length)
    $offset = 6 + $sizes.Length * 16
    $buffers = [System.Collections.Generic.List[byte[]]]::new()
    foreach ($size in $sizes) {
        $bitmap=[System.Drawing.Bitmap]::new($size,$size)
        $g=[System.Drawing.Graphics]::FromImage($bitmap)
        $g.SmoothingMode='AntiAlias'
        $g.ScaleTransform($size/64,$size/64)
        $shape=[System.Drawing.Drawing2D.GraphicsPath]::new()
        $shape.AddArc(1,1,26,26,180,90)
        $shape.AddArc(37,1,26,26,270,90)
        $shape.AddArc(37,37,26,26,0,90)
        $shape.AddArc(1,37,26,26,90,90)
        $shape.CloseFigure()
        $fill=[System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#2558D9'))
        $g.FillPath($fill,$shape)
        $pen=[System.Drawing.Pen]::new([System.Drawing.Color]::White,4.6)
        $pen.StartCap='Round'
        $pen.EndCap='Round'
        $g.DrawLine($pen,21,21,10,32)
        $g.DrawLine($pen,10,32,21,43)
        $g.DrawLine($pen,43,21,54,32)
        $g.DrawLine($pen,54,32,43,43)
        $g.DrawLine($pen,37,15,27,49)
        $buffer = [System.IO.MemoryStream]::new()
        $bitmap.Save($buffer,[System.Drawing.Imaging.ImageFormat]::Png)
        $buffers.Add($buffer.ToArray())
        $writer.Write([byte]($size%256))
        $writer.Write([byte]($size%256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$buffer.Length)
        $writer.Write([uint32]$offset)
        $offset+=$buffer.Length
        $buffer.Dispose()
        $pen.Dispose()
        $fill.Dispose()
        $shape.Dispose()
        $g.Dispose()
        $bitmap.Dispose()
    }
    foreach ($data in $buffers) { $writer.Write([byte[]]$data) }
} finally {
    $writer.Dispose()
    $stream.Dispose()
}
