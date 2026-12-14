Add-Type -AssemblyName System.Drawing
$sizes = 16,24,32,48,64,128,256
$entries = @()

function RoundRect($x,$y,$w,$h,$r){
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $d = $r*2
  $p.AddArc($x,$y,$d,$d,180,90); $p.AddArc($x+$w-$d,$y,$d,$d,270,90)
  $p.AddArc($x+$w-$d,$y+$h-$d,$d,$d,0,90); $p.AddArc($x,$y+$h-$d,$d,$d,90,90)
  $p.CloseFigure(); return $p
}

foreach ($s in $sizes) {
  $bmp = New-Object System.Drawing.Bitmap($s,$s)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
  $g.Clear([System.Drawing.Color]::Transparent)

  $bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255,20,21,25))
  $rr = RoundRect 0 0 $s $s ([Math]::Max(2,[int]($s*0.22)))
  $g.FillPath($bg,$rr)

  $red = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255,229,72,77))
  $m = [int]($s*0.16)
  $g.FillEllipse($red,$m,$m,$s-2*$m,$s-2*$m)

  $font = New-Object System.Drawing.Font("Segoe UI",[float]($s*0.40),[System.Drawing.FontStyle]::Bold)
  $sf = New-Object System.Drawing.StringFormat
  $sf.Alignment='Center'; $sf.LineAlignment='Center'
  $rect = New-Object System.Drawing.RectangleF(0,0,$s,$s)
  $g.DrawString("A",$font,[System.Drawing.Brushes]::White,$rect,$sf)
  $g.Dispose()

  $ms = New-Object System.IO.MemoryStream
  $bmp.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png)
  $entries += ,@($s,$ms.ToArray())
  $bmp.Dispose(); $ms.Dispose()
}

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($out)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$entries.Count)
$offset = 6 + 16*$entries.Count
foreach ($e in $entries) {
  $s=$e[0]; $b=$e[1]
  $dim = 0; if ($s -lt 256) { $dim = $s }
  $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
  $bw.Write([uint16]1); $bw.Write([uint16]32)
  $bw.Write([uint32]$b.Length); $bw.Write([uint32]$offset)
  $offset += $b.Length
}
foreach ($e in $entries) { $bw.Write($e[1]) }
$bw.Flush()
$dest = Join-Path $PSScriptRoot "src\app.ico"
[System.IO.File]::WriteAllBytes($dest,$out.ToArray())
$bw.Dispose(); $out.Dispose()
Write-Host "icon -> $dest"