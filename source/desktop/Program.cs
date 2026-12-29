// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Globalization;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CyberDice {
    static class Output {
        public static string Format(string[] values,string fmt) {
            if(fmt=="json") return "[\""+String.Join("\",\"",values)+"\"]";
            if(fmt=="csv") return "index,value\r\n"+String.Join("\r\n",values.Select((s,i)=>(i+1)+","+s));
            return String.Join(Environment.NewLine,values);
        }
        public static void Save(string path,string content,bool overwrite) {
            path=Path.GetFullPath(path);
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllText(tmp,content+Environment.NewLine,new UTF8Encoding(false));
                if(overwrite&&File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            } finally { if(File.Exists(tmp)) File.Delete(tmp); }
        }
    }
    static class Program {
        [DllImport("kernel32.dll")] static extern bool FreeConsole();
        [DllImport("kernel32.dll")] static extern uint GetConsoleProcessList(uint[] list,uint len);
        const string Help=@"CyberDice   /   J3R180 · ALG_TRNG
  CyberDice                         打开图形界面
  CyberDice readers                 列出实体读卡器
  CyberDice status                  检查卡端版本与随机源
  CyberDice license                 查看 MITNC-1.1 许可证全文
  CyberDice D20 [-n 10]             直接掷骰
  CyberDice roll 24 --count 12      面数 2 至 2147483647
  CyberDice random --min -5 --max 9 -n 20
  CyberDice random --min 0.01 --max 1 --digits 4 -n 50
  CyberDice random --min -1 --max 2 --places 3 -n 100
  CyberDice raw 32                  返回 1 至 1000000 字节的十六进制

  -n, --count 1..100000      默认 1；random 默认范围 [1,100]，含边界
  --digits 1..30             有效数字，保留尾零
  --places 0..30             固定小数位；与 --digits 互斥
  --format text|csv|json     JSON 使用字符串以保留精度
  --out PATH                 保存到新文件，默认按扩展名选择格式
  --reader ""NAME""            使用完整读卡器名称
  Ctrl+C                     取消当前批次";
        static int Integer(string s,int min,int max,string label) {
            int value;
            if(!Int32.TryParse(s,out value)||value<min||value>max)
                throw new ArgumentException(label+"范围为 "+min+" 至 "+max);
            return value;
        }
        [STAThread]
        public static int Main(string[] args) {
            CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;
            bool gui=args.Length==0 || (args.Length==1&&args[0].Equals("gui",StringComparison.OrdinalIgnoreCase));
            try {
                if(gui) {
                    if(GetConsoleProcessList(new uint[2],2)==1) FreeConsole();
                    return WindowApp.Open();
                }
                Console.OutputEncoding=new UTF8Encoding(false);
                return Cli(args);
            } catch(OperationCanceledException) {Console.Error.WriteLine("已取消");return 130;}
            catch(Exception e) {
                if(gui) System.Windows.MessageBox.Show(e.GetBaseException().Message,"CyberDice");
                else Console.Error.WriteLine("CyberDice: "+e.Message);
                return e is ArgumentException?2:1;
            }
        }
        static int Cli(string[] args) {
            string op=args[0].ToLowerInvariant();
            if(new[]{"-h","--help","help","/?"}.Contains(op)) { Console.WriteLine(Help);return 0; }
            if(op=="license"&&args.Length==1) {
                using(var file=new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("LICENSE")))
                    Console.Write(file.ReadToEnd());
                return 0;
            }
            if(op=="readers"&&args.Length==1) {
                foreach(string name in Card.Readers()) Console.WriteLine(name);
                return 0;
            }
            int idx=1,raw=0;
            Plan plan=new Plan();
            string fmt=null,path=null;
            if(op=="roll"||Regex.IsMatch(op,@"^d[0-9]+$")) {
                if(op=="roll"&&idx>=args.Length) throw new ArgumentException("请提供面数，例如 roll D20");
                string sides=op=="roll"?args[idx++]:op;
                plan.Sides=Integer(Regex.Replace(sides,@"^[dD]",""),2,Int32.MaxValue,"面数");
                op="roll";
            } else if(op=="raw") raw=idx<args.Length&&!args[idx].StartsWith("--")?Integer(args[idx++],1,1000000,"字节数"):32;
            else if(op!="status"&&op!="random") throw new ArgumentException("未知命令。使用 --help 查看用法");
            var seen=new HashSet<string>();
            while(idx<args.Length) {
                string key=args[idx++].ToLowerInvariant();
                if(key=="-n") key="--count";
                if(!seen.Add(key)||idx==args.Length) throw new ArgumentException(key+" 重复或缺少值");
                string value=args[idx++];
                if(key=="--reader"&&value.Trim().Length>0) plan.Reader=value;
                else if(key=="--out"&&op!="status") path=value;
                else if(key=="--format"&&op!="status") fmt=value.ToLowerInvariant();
                else if(key=="--count"&&(op=="roll"||op=="random")) plan.Count=Integer(value,1,100000,"数量");
                else if(key=="--min"&&op=="random") plan.Min=value;
                else if(key=="--max"&&op=="random") plan.Max=value;
                else if(key=="--digits"&&op=="random") plan.Digits=Integer(value,1,30,"有效数字");
                else if(key=="--places"&&op=="random") plan.Places=Integer(value,0,30,"小数位数");
                else throw new ArgumentException("此命令不支持参数 "+key);
            }
            if(path!=null&&File.Exists(path)) throw new IOException("文件已存在，请选择新文件名");
            if(fmt==null) {
                string ext=path==null?"":Path.GetExtension(path).ToLowerInvariant();
                fmt=ext==".csv"?"csv":ext==".json"?"json":"text";
            }
            if(fmt!="text"&&fmt!="json"&&fmt!="csv") throw new ArgumentException("格式可选 text、csv 或 json");
            var cancel=new CancellationTokenSource();
            Console.CancelKeyPress+=(s,e)=>{ e.Cancel=true;cancel.Cancel(); };
            string[] values;
            if(op=="status"||op=="raw") {
                using(var c=new Card(plan.Reader)) {
                    if(op=="status") {
                        Console.WriteLine(c.Reader+"  /  "+c.Protocol+"\nAID "+Card.Aid+"  /  CyberDice v1  /  ALG_TRNG (03)");
                        return 0;
                    }
                    StringBuilder sb=new StringBuilder();
                    while(raw>0) {
                        cancel.Token.ThrowIfCancellationRequested();
                        int len=Math.Min(240,raw);
                        sb.Append(Card.Hex(c.Read(len))); raw-=len;
                    }
                    values=new[]{sb.ToString()};
                }
            } else values=plan.Run(cancel.Token,null).Values;
            string result=Output.Format(values,fmt);
            if(path==null) Console.WriteLine(result);
            else Output.Save(path,result,false);
            return 0;
        }
    }
}
