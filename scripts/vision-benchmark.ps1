param([string]$Model='qwen3-vl:4b-instruct')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$uri='http://127.0.0.1:11434/api'
if (!(Invoke-RestMethod "$uri/status").cloud.disabled) { throw 'Require offline Ollama' }
$installed=(Invoke-RestMethod "$uri/tags").models | Where-Object { $_.name -ceq $Model -and !$_.remote_model }
if (!$installed -or $Model -match 'cloud') { throw 'Require an installed local model' }
$canvas=New-Object Drawing.Bitmap 768,384
$g=[Drawing.Graphics]::FromImage($canvas)
$font=New-Object Drawing.Font 'Segoe UI',24
try {
    $g.Clear([Drawing.Color]::White)
    $g.DrawString('Practice workspace',$font,[Drawing.Brushes]::Black,30,40)
    $g.DrawRectangle([Drawing.Pens]::Black,25,170,530,90)
    $g.DrawString('Visual test code 4827',$font,[Drawing.Brushes]::Black,45,190)
    foreach($width in 768,384,768,384,384,768,768,384) {
        $image=New-Object Drawing.Bitmap $canvas,$width,([int]($width/2))
        $stream=New-Object IO.MemoryStream
        $image.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
        $request=@{model=$Model;stream=$false;keep_alive='5m';options=@{temperature=0;num_predict=16;num_ctx=2048};messages=@(@{role='user';content='Return only the four digit visual test code.';images=@([Convert]::ToBase64String($stream.ToArray()))})}
        $image.Dispose()
        $stream.Dispose()
        $r=Invoke-RestMethod "$uri/chat" -Method Post -ContentType application/json -Body ($request|ConvertTo-Json -Depth 8) -TimeoutSec 120
        "$Model width=$width ms=$([int]($r.total_duration/1e6)) load=$([int]($r.load_duration/1e6)) eval=$([int]($r.prompt_eval_duration/1e6)) answer=$($r.message.content)"
    }
} finally { $font.Dispose(); $g.Dispose(); $canvas.Dispose() }
