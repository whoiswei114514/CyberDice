// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Shell;
using Microsoft.Win32;

namespace CyberDice {
    sealed class WindowApp {
        readonly Window win;
        readonly Stage stage=new Stage();
        readonly List<Draw> history=new List<Draw>();
        readonly Dictionary<int,Button> presets=new Dictionary<int,Button>();
        bool random,changing,checking,closed;
        CancellationTokenSource running,fitting;
        bool rollAfterFit;
        int visible=20;
        T Get<T>(string name) where T:class {return (T)win.FindName(name);}
        Button B(string name){return Get<Button>(name);}
        ComboBox C(string name){return Get<ComboBox>(name);}
        TextBox F(string name){return Get<TextBox>(name);}
        TextBlock T(string name){return Get<TextBlock>(name);}
        string Field(string name){return F(name).Text.Trim();}
        static Brush ColorOf(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
        string Reader {get {return C("Readers").SelectedItem as string;}}
        Mesh Current {get{return C("Shapes").SelectedItem as Mesh;}}
        public static int Open(){
            var app=new Application();
            var ui=new WindowApp();
            return app.Run(ui.win);
        }
        public WindowApp(){
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                win=(Window)XamlReader.Load(stream);
            WindowChrome.SetWindowChrome(win,new WindowChrome { CaptionHeight=0, GlassFrameThickness=new Thickness(0),
                CornerRadius=new CornerRadius(0),ResizeBorderThickness=new Thickness(6),UseAeroCaptionButtons=false });
            Rect area=SystemParameters.WorkArea;
            win.Width=Math.Min(1088,area.Width*.96);
            win.Height=Math.Min(744,area.Height*.96);
            Get<Grid>("Bar").MouseLeftButtonDown+=(s,e)=>{
                if(e.ClickCount==2)Maximize();
                else if(e.LeftButton==MouseButtonState.Pressed)win.DragMove();
            };
            B("Exit").Click+=(s,e)=>win.Close();
            B("Minimize").Click+=(s,e)=>win.WindowState=WindowState.Minimized;
            B("Maximize").Click+=(s,e)=>Maximize();
            win.Closed+=(s,e)=>{closed=true;stage.Stop();CancelFit();if(running!=null)running.Cancel();};
            win.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape&&running!=null)running.Cancel();
                if(e.Key==Key.Escape)rollAfterFit=false;
                if(e.Key==Key.Space && !(Keyboard.FocusedElement is Control) && running==null)Generate();
            };
            Get<Grid>("StageHost").Children.Add(stage);
            PresetButtons("Presets",new[]{4,6,8,10,12,20,100},true);
            PresetButtons("Quantities",new[]{1,10,100},false);
            B("Plus").Click+=(s,e)=>Increment(1);
            B("Minus").Click+=(s,e)=>Increment(-1);
            B("ResetView").Click+=(s,e)=>{if(Current!=null)stage.Show(Current,visible,false);};
            B("DiceTab").Click+=(s,e)=>Switch(false);
            B("RangeTab").Click+=(s,e)=>Switch(true);
            C("Mode").ItemsSource=new[]{"整数","固定小数位","有效数字"};
            C("Mode").SelectedIndex=0;
            foreach(string key in new[]{"Low","High","Digits"})F(key).TextChanged+=(s,e)=>RangePreview();
            C("Mode").SelectionChanged+=(s,e)=>RangePreview();
            F("Sides").TextChanged+=(s,e)=>Match();
            C("Shapes").SelectionChanged+=(s,e)=>Preview();
            C("Readers").SelectionChanged+=(s,e)=>{if(!changing)Detect(false);};
            C("History").SelectionChanged+=(s,e)=>{if(!changing)Display();};
            B("Reconnect").Click+=(s,e)=>Detect(true);
            B("Generate").Click+=(s,e)=>Generate();
            B("Copy").Click+=(s,e)=>Save(true);
            B("Export").Click+=(s,e)=>Save(false);
            win.Loaded+=(s,e)=>{Switch(false);Detect(true);};
        }
        void Maximize() {
            win.WindowState=win.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
        }
        void PresetButtons(string key,int[] options,bool dice) {
            foreach(int n in options) {
                var btn=new Button { Content=(dice?"D":"")+n, FontSize=13,Margin=new Thickness(3,0,3,0),Padding=new Thickness(1,0,1,0) };
                if(dice)presets.Add(n,btn);
                btn.Click+=(s,e)=>F(dice?"Sides":"Count").Text=n.ToString();
                Get<Panel>(key).Children.Add(btn);
            }
        }
        void Increment(int v) {
            int n;
            Int32.TryParse(Field("Count"),out n);
            F("Count").Text=Math.Min(100000,Math.Max(1,(long)n+v)).ToString();
        }
        void Highlight(Button b,bool on,bool tab) {
            b.Background=ColorOf(on?(tab?"#343753":"#393763"):(tab?"Transparent":"#222638"));
            b.BorderBrush=ColorOf(on?(tab?"#494D6B":"#ABA2FF"):(tab?"Transparent":"#363A50"));
            b.Foreground=ColorOf(on?"#F6F5FF":"#ABB1CE");
        }
        void Switch(bool range) {
            CancelFit();
            random=range;
            Highlight(B("DiceTab"),!random,true);Highlight(B("RangeTab"),random,true);
            foreach(string name in new[]{"Numeric","RangeForm"}) Get<UIElement>(name).Visibility=random?Visibility.Visible:Visibility.Collapsed;
            foreach(string name in new[]{"StageHost","DiceForm","ResetView"}) Get<UIElement>(name).Visibility=random?Visibility.Collapsed:Visibility.Visible;
            T("Action").Text=random?"生成随机数":"掷骰子";
            if(random) RangePreview(); else Match();
        }
        void CancelFit() {
            rollAfterFit=false;
            if(fitting!=null) fitting.Cancel();
            fitting=null;
        }
        async void Match() {
            CancelFit();
            if(random || closed)return;
            int n;
            if(!Int32.TryParse(Field("Sides"),out n)||n<2) {
                C("Shapes").ItemsSource=null;
                C("Shapes").ToolTip=null;
                T("Source").Text="";
                T("Legend").Text="面数范围  2 至 2147483647";
                Get<Grid>("StageHost").Opacity=.32;
                return;
            }
            foreach(var pair in presets)Highlight(pair.Value,pair.Key==n,false);
            if(Current!=null&&Current.Sides==n) {Preview();return;}
            stage.Stop();
            C("Shapes").ItemsSource=null;
            C("Shapes").ToolTip=null;
            Get<Grid>("StageHost").Opacity=.25;
            T("DieTitle").Text="D"+n;
            T("Source").Text="";
            T("ShapeName").Text="正在计算模型…";
            T("Legend").Text="预览";
            using(var job=new CancellationTokenSource()) {
                fitting=job;
                try {
                    Mesh[] choices=await Task.Run(()=>Mesh.For(n,job.Token),job.Token);
                    if(job!=fitting)return;
                    C("Shapes").ItemsSource=choices;
                    C("Shapes").SelectedIndex=0;
                } catch(OperationCanceledException) { return; }
                catch(Exception ex) {
                    if(job==fitting) {
                        T("ShapeName").Text="模型计算失败";
                        Say(ex.Message,true);
                    }
                    return;
                } finally {
                    if(job==fitting) fitting=null;
                }
            }
            if(rollAfterFit) { rollAfterFit=false; Generate(); }
        }
        void Preview() {
            if(Current==null||random)return;
            Get<Grid>("StageHost").Opacity=1;
            T("DieTitle").Text="D"+Current.Sides;
            T("ShapeName").Text=Current.Name;
            string detail="J3R180   /   TRNG";
            string hint="可切换同面数的模型。拖动骰子可从不同角度查看各面。";
            if(Current.Sides>Mesh.MaxFitted) {
                hint="仅用百面模型示意，实际点数范围为 1 至 "+Current.Sides+"。";
            } else if(Current.AreaRatio>1+1e-9) {
                detail="各面面积不同";
                hint="最大面面积是最小面的 "+Current.AreaRatio.ToString("0.###")+" 倍。切换至首项可使用等面积模型。";
            } else if(Current.Voronoi) {
                string[] names={"","","","三角形","四边形","五边形","六边形","七边形","八边形"};
                detail=String.Join("   ·   ",Current.Faces.GroupBy(f=>f.Length).OrderBy(g=>g.Key)
                    .Select(g=>(g.Key<names.Length?names[g.Key]:g.Key+" 边形")+" × "+g.Count()));
                hint="按面数实时计算，各个平面的实际面积相等。可拖动到正面查看。";
            }
            T("Source").Text=detail;
            C("Shapes").ToolTip=hint;
            visible=Current.Sides;
            T("Legend").Text="预览  ·  拖动旋转";
            stage.Show(Current,visible,false);
        }
        void RangePreview() {
            if(!random)return;
            int mode=C("Mode").SelectedIndex;
            Get<StackPanel>("DigitsGroup").Visibility=mode==0?Visibility.Hidden:Visibility.Visible;
            T("DieTitle").Text="随机数";
            T("ShapeName").Text="闭区间";
            T("Source").Text="J3R180   /   TRNG";
            T("Precision").Text=mode==0?"整数":Field("Digits")+(mode==1?" 位小数":" 位有效数字");
            T("Number").Text="—";
            T("RangeText").Text=Field("Low")+"   ≤   x   ≤   "+Field("High");
            T("Legend").Text="预览";
        }
        static int Input(string text,int min,int max,string label){
            int value;
            if(!Int32.TryParse(text,out value)||value<min||value>max)
                throw new ArgumentException(label+"范围为 "+min+" 至 "+max);
            return value;
        }
        Plan ReadPlan(){
            var p=new Plan { Count=Input(Field("Count"),1,100000,"数量"),Reader=Reader };
            if(!random)p.Sides=Input(Field("Sides"),2,Int32.MaxValue,"面数");
            else {
                p.Min=Field("Low"); p.Max=Field("High");
                if(C("Mode").SelectedIndex==1)p.Places=Input(Field("Digits"),0,30,"小数位数");
                if(C("Mode").SelectedIndex==2)p.Digits=Input(Field("Digits"),1,30,"有效数字");
            }
            p.Validate();return p;
        }
        void Say(string msg,bool error) {
            T("Message").Text=msg;T("Message").ToolTip=msg;
            T("Message").Foreground=ColorOf(error?"#FFA9A9":"#9DA5C4");
        }
        void Status(string text,bool ready) {
            T("State").Text=text;
            var color=ColorOf(ready?"#72E7C2":"#F7C387");
            Get<System.Windows.Shapes.Ellipse>("Led").Fill=color;T("State").Foreground=color;
        }
        void Controls(bool active) {
            foreach(string key in new[]{"DiceTab","RangeTab","DiceForm","RangeForm","Minus","Plus","Quantities","Count","Reconnect","Readers"})
                Get<UIElement>(key).IsEnabled=active;
        }
        async void Detect(bool refresh) {
            if(checking||running!=null)return;
            checking=true;
            string selected=Reader;
            C("Readers").IsEnabled=B("Reconnect").IsEnabled=B("Generate").IsEnabled=false;
            Status("正在检测",false);
            try {
                if(refresh) {
                    var names=await Task.Run(()=>Card.Readers());
                    changing=true; C("Readers").ItemsSource=names;
                    C("Readers").SelectedItem=names.Contains(selected)?selected:names.Length==1?names[0]:null;
                    selected=Reader;changing=false;
                }
                var info=await Task.Run(()=>{using(var c=new Card(selected))return new[]{c.Reader,c.Protocol};});
                changing=true;C("Readers").SelectedItem=info[0];changing=false;
                Status("TRNG 已连接",true);
                Say(info[1]+"   ·   ALG_TRNG   ·   按 Enter 生成，Esc 取消",false);
            } catch(Exception e) { Status("未连接",false);Say(e.Message,true); }
            finally {
                changing=checking=false;
                C("Readers").IsEnabled=B("Reconnect").IsEnabled=B("Generate").IsEnabled=true;
            }
        }
        async void Generate() {
            if(checking)return;
            if(running!=null){running.Cancel();return;}
            Plan p;
            try {p=ReadPlan();}
            catch(Exception e){Say(e.Message,true);return;}
            if(!random && fitting!=null) { rollAfterFit=true;return; }
            if(!random && (Current==null || Current.Sides!=p.Sides)) {
                Say("请重新输入面数以计算模型。",true);return;
            }
            Controls(false);
            running=new CancellationTokenSource();
            var token=running.Token;
            T("Action").Text="取消   ·   0%";
            Say("正在从智能卡取样…",false);
            var report=new Progress<int>(pct=>{if(running!=null && !closed)T("Action").Text="取消   ·   "+pct+"%";});
            Draw d;
            try {
                d=await Task.Run(()=>p.Run(token,((IProgress<int>)report).Report),token);
                token.ThrowIfCancellationRequested();
            } catch(OperationCanceledException) {Say("已取消本批次。",false);return;}
            catch(Exception e){Status("读取失败",false);Say(e.Message,true);return;}
            finally {
                running.Dispose();running=null;Controls(true);
                T("Action").Text=random?"生成随机数":"掷骰子";
            }
            if(closed)return;
            Status("TRNG 已连接",true);
            T("Legend").Text=d.Values.Length>1?"最后一枚  ·  "+d.Values.Last():"本次结果  ·  "+d.Values[0];
            if(!random) {
                visible=Int32.Parse(d.Values.Last());
                stage.Show(Current,visible,true);
            } else {
                T("Number").Text=d.Values.Last();
                T("Legend").Text=d.Values.Length>1?"最后一个数":"本次结果";
            }
            history.Insert(0,d);
            while(history.Count>30 || history.Sum(h=>h.Values.Length)>300000) history.RemoveAt(history.Count-1);
            changing=true;
            C("History").Visibility=Visibility.Visible;
            C("History").ItemsSource=history.Select((h,i)=>h.Time.ToString("HH:mm:ss")+"   ·   "+h.Label+"   ×   "+h.Values.Length+(i==0?"   最新":"")).ToArray();
            C("History").SelectedIndex=0;
            changing=false;Display();
        }
        Draw Selected { get {int i=C("History").SelectedIndex;return i<0||i>=history.Count?null:history[i];} }
        void Display() {
            var d=Selected;
            if(d==null)return;
            int n=d.Values.Length;
            T("Stats").Text=n+" 项";
            if(d.Label.StartsWith("D")&&n>1)
                T("Stats").Text+="     合计  "+d.Values.Sum(s=>Int64.Parse(s));
            T("Results").Text=String.Join("    ",d.Values.Take(200));
            T("Results").Foreground=ColorOf("#DDDFFF");
            T("Results").FontFamily=new FontFamily("Consolas");
            T("Results").FontSize=19;
            Get<ScrollViewer>("Scroll").ScrollToTop();
            B("Copy").IsEnabled=B("Export").IsEnabled=true;
            Say((n>200?"预览前 200 项，复制和导出包含全部 "+n+" 项    ·    ":"")+d.Reader+"   /   "+d.Protocol+"   ·   "+d.Requests+" 次取样指令",false);
        }
        void Save(bool copy) {
            var d=Selected;
            if(d==null)return;
            try {
                if(copy) {
                    Clipboard.SetText(Output.Format(d.Values,"text"));
                    Say("已复制 "+d.Values.Length+" 项。",false);return;
                }
                var dialog=new SaveFileDialog {Filter="CSV 表格|*.csv|文本文件|*.txt|JSON 文件|*.json",DefaultExt=".csv",
                    FileName="CyberDice_"+d.Time.ToString("yyyyMMdd_HHmmss"),AddExtension=true,OverwritePrompt=true};
                if(dialog.ShowDialog(win)!=true)return;
                string ext=Path.GetExtension(dialog.FileName).ToLowerInvariant();
                Output.Save(dialog.FileName,Output.Format(d.Values,ext==".json"?"json":ext==".txt"?"text":"csv"),true);
                Say("已导出 "+d.Values.Length+" 项至 "+dialog.FileName,false);
            } catch(Exception e){Say(e.Message,true);}
        }
    }
}
