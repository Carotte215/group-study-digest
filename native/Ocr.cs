using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;

internal static class QqOcr {
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr w,IntPtr dc,uint flags);
    static OcrEngine engine;
    static OcrResult Recognize(Bitmap image) {
        if(engine==null){
            var lang=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l=>l.LanguageTag.StartsWith("zh",StringComparison.OrdinalIgnoreCase));
            if(lang!=null)engine=OcrEngine.TryCreateFromLanguage(lang);
        }
        if(engine==null)throw new InvalidOperationException("ocr_not_installed");
        int w=image.Width,h=image.Height;
        if(w>OcrEngine.MaxImageDimension||h>OcrEngine.MaxImageDimension)throw new InvalidOperationException("ocr_size");
        var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        var bytes=new byte[4*w*h];
        try {for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(data.Scan0,data.Stride*y),bytes,y*w*4,w*4);}
        finally {image.UnlockBits(data);}
        for(int i=3;i<bytes.Length;i+=4)bytes[i]=255;
        using(var bitmap=new SoftwareBitmap(BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore)){
            using(var writer=new Windows.Storage.Streams.DataWriter()){
                writer.WriteBytes(bytes);
                bitmap.CopyFromBuffer(writer.DetachBuffer());
            }
            var op=engine.RecognizeAsync(bitmap);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(op.Status==Windows.Foundation.AsyncStatus.Started){
                if(watch.ElapsedMilliseconds>8000){op.Cancel();throw new InvalidOperationException("ocr_timeout");}
                System.Threading.Thread.Sleep(20);
            }
            return op.GetResults();
        }
    }
    static string Norm(string value){return Regex.Replace(value.Normalize(NormalizationForm.FormKC),@"\s","").ToLowerInvariant();}
    public static List<Row> Read(Target t){
        t.Guard();Target.Rect rect;
        if(!Target.GetClientRect(t.handle,out rect)||rect.right<260||rect.bottom<240||rect.right>4200||rect.bottom>4200)throw new InvalidOperationException("ocr_size");
        using(var bmp=new Bitmap(rect.right,rect.bottom,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(bmp)){
                var dc=g.GetHdc();
                try{if(!PrintWindow(t.handle,dc,3))throw new InvalidOperationException("capture_failed");}
                finally{g.ReleaseHdc(dc);}
            }
            t.Guard();
            var result=Recognize(bmp);
            if(result.Lines.Count==0)throw new InvalidOperationException("ocr_empty");
            bool title=false;var rows=new List<Row>();
            foreach(var l in result.Lines){
                if(l.Words.Count==0)continue;
                double y=l.Words[0].BoundingRect.Y;
                if(y<rect.bottom*.15&&Regex.Replace(Norm(l.Text),@"\(\d+\)$","")==Norm(t.src.group)){title=true;continue;}
                if(y<rect.bottom*.14||y>rect.bottom*.67||!title)continue;
                string line=l.Text.Trim();
                string compact=Regex.Replace(line,@"\s*[:：]\s*",":");
                if(Row.IsTime(compact))line=compact;
                if(line.Length>0)rows.Add(new Row(line));
            }
            if(!title)throw new InvalidOperationException("title_not_verified");
            return rows;
        }
    }
    internal static int SelfTest(){
        try{
            using(var b=new Bitmap(700,160,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(b))
            using(var f=new Font("Microsoft YaHei",28)){
                g.Clear(Color.White);g.DrawString("技术研讨 2026",f,Brushes.Black,25,25);
                var r=Recognize(b);
                return Norm(r.Text).Contains("2026")&&Norm(r.Text).Contains("技术")?0:18;
            }
        }catch{return 19;}
    }
}
