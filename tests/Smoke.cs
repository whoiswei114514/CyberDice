// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Threading.Tasks;
class Smoke {
    static Window w;
    static T G<T>(string n) where T:class{return (T)w.FindName(n);}
    static void Hit(string n){G<Button>(n).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static string Txt(string n){return G<TextBlock>(n).Text;}
    static void Set(string n,string value){G<TextBox>(n).Text=value;}
    static void Snap(string name) {
        w.UpdateLayout();
        var visual=(FrameworkElement)w.Content;
        var img=new RenderTargetBitmap(1088,744,96,96,PixelFormats.Pbgra32);
        img.Render(visual);
        var enc=new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        using(var file=File.Create(".build/"+name+".png"))enc.Save(file);
        Console.WriteLine(name+" "+Txt("State")+" "+Txt("Legend")+" "+Txt("Message"));
    }
    static async Task Wait(string n,string done) {
        for(int i=0;i<100;i++){await Task.Delay(100);if(Txt(n)==done)return;}
        throw new Exception(Txt(n)+": "+Txt("Message"));
    }
    static async Task SelectDie(string sides) {
        Set("Sides",sides);
        for(int i=0;i<200;i++) {
            if(G<ComboBox>("Shapes").SelectedItem!=null && Txt("DieTitle")=="D"+sides)return;
            await Task.Delay(25);
        }
        throw new Exception("D"+sides+" "+Txt("ShapeName")+": "+Txt("Message"));
    }
    [STAThread]static int Main(string[] args) {
        CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;
        var app=new Application();
        var asm=Assembly.LoadFrom(Path.GetFullPath("CyberDice.exe"));
        var t=asm.GetType("CyberDice.WindowApp");
        var ui=Activator.CreateInstance(t);
        w=(Window)t.GetField("win",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-4500;w.Top=-3500;
        w.ShowInTaskbar=false;w.ShowActivated=false;w.Width=1088;w.Height=744;
        w.ContentRendered+=async (s,e)=>{
            try {
                if(args.Contains("--preview")) {
                    await SelectDie("20");
                    Set("Sides","247"); Set("Sides","255"); Set("Sides","1");
                    await Task.Delay(200);
                    if(G<ComboBox>("Shapes").SelectedItem!=null)throw new Exception("stale model after invalid input");
                    Set("Sides","256"); Hit("RangeTab");
                    await Task.Delay(150);
                    if(Txt("DieTitle")!="随机数")throw new Exception("stale model after tab switch");
                    Hit("DiceTab");
                    foreach(string sides in new[]{"4","12","24","50","100","256","257"}) {
                        await SelectDie(sides);
                        var models=G<ComboBox>("Shapes");
                        if(models.Items.Count<1 || Txt("DieTitle")!="D"+sides)throw new Exception("model "+sides);
                        if(sides=="100" && !Txt("Source").Contains("六边形 × 88"))throw new Exception("D100");
                        for(int i=0;i<models.Items.Count;i++) {
                            models.SelectedIndex=i; Hit("ResetView"); w.UpdateLayout();
                        }
                    }
                    Hit("RangeTab"); Set("Low","-1"); Set("High","1");
                    G<ComboBox>("Mode").SelectedIndex=2; Set("Digits","4");
                    if(!Txt("Precision").Contains("4 位有效数字"))throw new Exception("precision");
                    Hit("DiceTab"); Set("Sides","247"); Set("Sides","50"); await SelectDie("100");
                    await Task.Delay(300); Snap("preview");
                    if(!Txt("Source").Contains("六边形 × 88"))throw new Exception("stale model after rapid input");
                    Console.WriteLine("PASS: WPF preview");app.Shutdown(0);return;
                }
                await Wait("State","TRNG 已连接");
                await SelectDie("20");
                Snap("home");
                Set("Count","10");Hit("Generate");await Wait("Action","掷骰子");
                await Task.Delay(850);Snap("dice");
                if(Txt("Results").Split(new char[]{' '},StringSplitOptions.RemoveEmptyEntries).Length!=10)throw new Exception("count");
                foreach(var sides in new[]{"2","3","4","6","7","8","10","12","14","20","24","26","30","32","37","48","50","60","62","100","120","255","256","257","2147483647"}) {
                    await SelectDie(sides);
                    var models=G<ComboBox>("Shapes");
                    for(int i=0;i<models.Items.Count;i++) {
                        models.SelectedIndex=i;
                        w.UpdateLayout();
                        if(sides=="24"||sides=="12"||sides=="6"||sides=="4"||sides=="50"||sides=="100"||sides=="256"||sides=="257")Snap("D"+sides+"-"+i);
                        if(sides=="100" && (i!=0 || !Txt("Source").Contains("五边形 × 12") || !Txt("Source").Contains("六边形 × 88")))throw new Exception("D100 shape: "+Txt("Source"));
                        if(sides=="14" && i==1 && !Txt("Source").Contains("面积不同"))throw new Exception("D14 mixed facets");
                        if(sides=="257" && !Txt("ShapeName").Contains("示意"))throw new Exception("D257 scope");
                    }
                }
                Hit("RangeTab");Set("Low","-0.01");Set("High","0.01");
                G<ComboBox>("Mode").SelectedIndex=2;Set("Digits","5");Set("Count","25");
                Hit("Generate");await Wait("Action","生成随机数");Snap("numbers");
                if(G<ComboBox>("History").Items.Count!=2)throw new Exception("history");
                G<ComboBox>("History").SelectedIndex=1;
                if(!Txt("Stats").StartsWith("10"))throw new Exception("switch batch");
                Set("Low","23");Hit("Generate");
                if(!Txt("Message").Contains("下限"))throw new Exception("validation");
                Hit("DiceTab");Set("Sides","100");Set("Count","12");
                Hit("Generate");await Wait("Action","掷骰子");await Task.Delay(900);
                var dice=Txt("Results").Split(new char[]{' '},StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
                if(dice.Length!=12 || dice.Min()<1 || dice.Max()>100 || !Txt("Legend").EndsWith("  "+dice.Last()))throw new Exception("D100 result mismatch");
                Snap("D100-roll");
                Hit("ResetView");Snap("D100-reset");
                Console.WriteLine("PASS");app.Shutdown(0);
            } catch(Exception ex){Console.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run(w);
    }
}
