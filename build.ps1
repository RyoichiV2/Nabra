param([switch]$Lab)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
if(-not (Test-Path -LiteralPath $fx)){$fx=Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319'}
$wpf=Join-Path $fx 'WPF'
if(-not (Test-Path -LiteralPath '.\Nabra.ico')){
 Add-Type -AssemblyName System.Drawing
 $icons=@(16,24,32,48,64,128,256)
 $mem=[IO.MemoryStream]::new()
 $bw=[IO.BinaryWriter]::new($mem)
 $bw.Write([short]0);$bw.Write([short]1);$bw.Write([short]$icons.Count)
 $ps=@()
 [int]$offset=6+16*$icons.Count
 foreach($size in $icons){
  $im=[Drawing.Bitmap]::new([int]$size,[int]$size)
  $g=[Drawing.Graphics]::FromImage($im)
  $g.SmoothingMode='AntiAlias'
  $g.ScaleTransform([single]($size/64),[single]($size/64))
  $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(117,230,194))
  $path=[Drawing.Drawing2D.GraphicsPath]::new()
  foreach($v in @(@(1,1,180),@(35,1,270),@(35,35,0),@(1,35,90))){$path.AddArc([int]$v[0],[int]$v[1],28,28,[int]$v[2],90)}
  $path.CloseFigure();$g.FillPath($brush,$path)
  $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(16,34,37),[single]5.4)
  $pen.StartCap='Round';$pen.EndCap='Round'
  $i=0;foreach($s in @(5,12,19,8,15,6)){
    $g.DrawLine($pen,[single](12+8*$i),[single](32-$s),[single](12+8*$i),[single](32+$s));$i++
  }
  $imageStream=[IO.MemoryStream]::new()
  $im.Save($imageStream,[Drawing.Imaging.ImageFormat]::Png)
  $ps+=,$imageStream.ToArray()
  $bw.Write([byte]($size%256));$bw.Write([byte]($size%256));$bw.Write([short]0)
  $bw.Write([short]1);$bw.Write([short]32);$bw.Write([int]$imageStream.Length);$bw.Write([int]$offset)
  $offset+=$imageStream.Length
  $g.Dispose();$im.Dispose();$pen.Dispose();$brush.Dispose();$path.Dispose();$imageStream.Dispose()
 }
 foreach($item in $ps){$bw.Write([byte[]]$item)}
 [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'Nabra.ico'),$mem.ToArray())
 $bw.Dispose();$mem.Dispose()
}
$opt=@('/nologo','/optimize+','/codepage:65001','/platform:anycpu','/win32icon:Nabra.ico','/resource:Skin.xaml,Skin.xaml','/win32manifest:Nabra.manifest','/r:System.Xaml.dll',"/r:$wpf\WindowsBase.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\PresentationFramework.dll")
if($Lab){$opt+=@('/target:exe','/define:LAB','/out:Nabra.Check.exe')}else{$opt+=@('/target:winexe','/out:Nabra.exe')}
& "$fx\csc.exe" @opt *.cs
if($LASTEXITCODE -ne 0){throw 'Build failed.'}
