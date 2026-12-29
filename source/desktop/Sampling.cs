// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;

namespace CyberDice {
    // All decimal operations use integers in units of 10^(-Scale).
    struct Number {
        public BigInteger Value;
        public int Scale;
        public static BigInteger Ten(int n) { return BigInteger.Pow(10,n); }
        public static Number Parse(string text) {
            text=(text??"").Trim();
            Match m=Regex.Match(text,@"^([+-]?)([0-9]*)(?:\.([0-9]*))?(?:[eE]([+-]?[0-9]{1,2}))?$");
            string frac=m.Groups[3].Value, digits=m.Groups[2].Value+frac;
            if(!m.Success||digits.Length<1||digits.Length>64)
                throw new ArgumentException("请输入十进制数字（最多 64 位，指数范围 ±99）");
            int e=m.Groups[4].Success?Int32.Parse(m.Groups[4].Value):0;
            Number v=new Number {Value=BigInteger.Parse(digits),Scale=frac.Length-e};
            if(m.Groups[1].Value=="-") v.Value=-v.Value;
            if(v.Scale<0) {v.Value*=Ten(-v.Scale); v.Scale=0;}
            return v;
        }
        public BigInteger At(int scale) { return Value*Ten(scale-Scale); }
        public static BigInteger Floor(BigInteger a,BigInteger b) { return a/b-(a%b<0?1:0); }
        public static BigInteger Ceil(BigInteger a,BigInteger b) { return -Floor(-a,b); }
        public static string Fixed(BigInteger a,int places) {
            string s=BigInteger.Abs(a).ToString().PadLeft(places+1,'0');
            return (a.Sign<0?"-":"")+(places==0?s:s.Insert(s.Length-places,"."));
        }
        public static BigInteger Round(BigInteger x,int digits,int direction) {
            int remove=BigInteger.Abs(x).ToString().Length-digits;
            if(remove<=0) return x;
            BigInteger unit=Ten(remove);
            if(direction<0) return Floor(x,unit)*unit;
            if(direction>0) return Ceil(x,unit)*unit;
            return x.Sign*((BigInteger.Abs(x)+unit/2)/unit)*unit;
        }
        public static string Significant(BigInteger rounded,int scale,int digits) {
            if(rounded.IsZero) return Fixed(0,digits-1);
            string s=BigInteger.Abs(rounded).ToString();
            int exponent=s.Length-1-scale;
            string mantissa=s.PadRight(digits,'0').Substring(0,digits);
            string sign=rounded.Sign<0?"-":"";
            if(exponent>=digits || exponent< -5 || (exponent==digits-1 && mantissa.EndsWith("0")))
                return sign+(digits>1?mantissa.Insert(1,"."):mantissa)+"e"+(exponent>=0?"+":"")+exponent;
            if(exponent<0) return sign+"0."+new string('0',-1-exponent)+mantissa;
            return sign+(exponent+1==digits?mantissa:mantissa.Insert(exponent+1,"."));
        }
    }

    sealed class Uniform {
        readonly Card card;
        readonly BigInteger size;
        readonly byte[] sample;
        readonly byte mask;
        readonly int chunk;
        byte[] pool=new byte[0];
        int pos;
        public Uniform(Card c,BigInteger size,int count) {
            card=c; this.size=size;
            if(size.Sign<=0) throw new ArgumentException("空区间");
            byte[] t=(size-1).ToByteArray();
            int n=t.Length;
            while(n>1&&t[n-1]==0) n--;
            sample=new byte[n+1]; // positive sign byte
            int high=t[n-1], bits=0;
            while(high>0){bits=2*bits+1; high>>=1;}
            mask=(byte)bits;
            chunk=Math.Min(240,Math.Max(16,n*Math.Min(count,240)));
        }
        public BigInteger Next() {
            for(int tries=0;tries<256;tries++) {
                for(int j=0;j<sample.Length-1;j++){
                    if(pos==pool.Length){pool=card.Read(chunk);pos=0;}
                    sample[j]=pool[pos++];
                }
                sample[sample.Length-2]&=mask;
                BigInteger x=new BigInteger(sample);
                if(x<size) return x;
            }
            throw new InvalidOperationException("卡片取样异常：连续拒绝次数过多");
        }
    }

    sealed class Draw {
        public string[] Values;
        public string Reader,Protocol,Label;
        public int Requests;
        public DateTime Time=DateTime.Now;
    }
    sealed class Plan {
        public int Count=1, Sides, Digits, Places=-1;
        public string Min="1",Max="100",Reader;
        BigInteger low,high;
        int scale;
        public string Label { get { return Sides>0?"D"+Sides:Digits>0?Digits+" 位有效数字":Places>=0?Places+" 位小数":"整数"; } }
        public void Validate() {
            if(Count<1||Count>100000) throw new ArgumentException("数量范围为 1 至 100000");
            if(Sides!=0) {
                if(Sides<2) throw new ArgumentException("面数范围为 2 至 2147483647");
                low=1; high=Sides; return;
            }
            if(Digits<0||Digits>30||Places< -1||Places>30||(Digits>0 && Places>=0))
                throw new ArgumentException("有效数字为 1 至 30 位，小数位为 0 至 30 位，二者只能选一项");
            Number a=Number.Parse(Min),b=Number.Parse(Max);
            scale=Math.Max(a.Scale,b.Scale);
            if(Digits>0) scale+=Digits+24;
            else scale=Math.Max(scale,Places);
            low=a.At(scale); high=b.At(scale);
            if(low>high) throw new ArgumentException("下限不能大于上限");
            if(Digits>0) {
                BigInteger first=Number.Round(low,Digits,1), last=Number.Round(high,Digits,-1);
                if(first>last) throw new ArgumentException("范围内没有满足有效位数的值，请增加位数");
                if(first==last) low=high=first;
            } else {
                BigInteger unit=Number.Ten(scale-Math.Max(Places,0));
                low=Number.Ceil(low,unit); high=Number.Floor(high,unit);
                if(low>high) throw new ArgumentException("范围内没有满足精度的数值");
            }
        }
        public Draw Run(CancellationToken cancel,Action<int> progress) {
            Validate();
            Draw d=new Draw {Values=new string[Count],Label=Label};
            using(Card c=new Card(Reader)) {
                d.Reader=c.Reader; d.Protocol=c.Protocol;
                int done=0, last=-1;
                Uniform sampler=Sides>0&&Sides<=32767?null:new Uniform(c,high-low+1,Count);
                while(done<Count) {
                    cancel.ThrowIfCancellationRequested();
                    if(sampler==null) {
                        byte[] values=c.Roll(Sides,Math.Min(Count-done,120));
                        for(int i=0;i<values.Length;i+=2) {
                            int v=values[i]*256+values[i+1];
                            if(v<1||v>Sides) throw new InvalidOperationException("卡端点数越界");
                            d.Values[done++]=v.ToString();
                        }
                    } else if(Digits>0) {
                        // Uniform linear grid, then round and reject values outside the requested interval.
                        BigInteger x;
                        do {
                            cancel.ThrowIfCancellationRequested();
                            x=Number.Round(low+sampler.Next(),Digits,0);
                        } while(x<low||x>high);
                        d.Values[done++]=Number.Significant(x,scale,Digits);
                    } else d.Values[done++]=Number.Fixed(low+sampler.Next(),Math.Max(Places,0));
                    int pct=100*done/Count;
                    if(progress!=null && pct!=last) {last=pct;progress(pct);}
                }
                d.Requests=c.Requests;
            }
            return d;
        }
    }
}
