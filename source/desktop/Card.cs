// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace CyberDice {
    // PC/SC short APDUs only. Each batch owns a single transaction.
    sealed class Card : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct IO { public uint protocol, size; }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct ReaderState {
            [MarshalAs(UnmanagedType.LPWStr)] public string name;
            public IntPtr user;
            public uint state,events,atrLength;
            [MarshalAs(UnmanagedType.ByValArray,SizeConst=36)] public byte[] atr;
        }
        const string DLL = "winscard.dll";
        [DllImport(DLL)] static extern uint SCardEstablishContext(uint scope, IntPtr a, IntPtr b, out IntPtr ctx);
        [DllImport(DLL)] static extern uint SCardReleaseContext(IntPtr ctx);
        [DllImport(DLL, CharSet=CharSet.Unicode)] static extern uint SCardListReadersW(IntPtr ctx, string group, [Out] char[] data, ref uint n);
        [DllImport(DLL, CharSet=CharSet.Unicode)] static extern uint SCardGetStatusChangeW(IntPtr ctx,uint timeout,[In,Out] ReaderState[] readers,uint count);
        [DllImport(DLL, CharSet=CharSet.Unicode)] static extern uint SCardConnectW(IntPtr ctx, string name, uint share, uint protocols, out IntPtr handle, out uint protocol);
        [DllImport(DLL)] static extern uint SCardBeginTransaction(IntPtr handle);
        [DllImport(DLL)] static extern uint SCardEndTransaction(IntPtr handle, uint action);
        [DllImport(DLL)] static extern uint SCardDisconnect(IntPtr handle, uint action);
        [DllImport(DLL)] static extern uint SCardTransmit(IntPtr handle, ref IO pci, byte[] data, uint count, IntPtr unused, [Out] byte[] reply, ref uint size);
        IntPtr context, handle;
        bool owned;
        IO pci;
        public string Reader { get; private set; }
        public const string Aid = "F04359424552444901";
        public const string Info = "444943450103F002";
        public int Requests { get; private set; }
        public string Protocol { get { return pci.protocol == 2 ? "T=1" : "T=0"; } }
        public static string Hex(byte[] data) { return BitConverter.ToString(data).Replace("-", ""); }
        static void Check(uint code) {
            if (code == 0) return;
            string msg = "读卡失败，请检查连接";
            switch (code) {
                case 0x8010002E: msg="未检测到读卡器"; break;
                case 0x8010000C: case 0x80100069: case 0x80100017: msg="请插入已安装 CyberDice 的智能卡"; break;
                case 0x8010000B: msg="读卡器被其他程序占用"; break;
                case 0x8010001D: msg="请启动 Windows 智能卡服务"; break;
                case 0x80100068: msg="卡片已复位，请重新连接"; break;
            }
            throw new InvalidOperationException(msg+"  ·  PC/SC "+code.ToString("X8"));
        }
        static string[] List(IntPtr ctx) {
            uint n=0;
            uint result=SCardListReadersW(ctx,null,null,ref n);
            if (result==0x8010002E) return new string[0];
            Check(result);
            char[] chars=new char[n];
            Check(SCardListReadersW(ctx,null,chars,ref n));
            return new string(chars).Split(new char[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
        }
        static bool Physical(string reader) {
            string s=reader.ToLowerInvariant();
            return !new[]{"virtual","oracle java card","uicc","esim","simulator","vpcd","windows hello","虚拟"}.Any(s.Contains);
        }
        public static string[] Readers() {
            IntPtr ctx;
            Check(SCardEstablishContext(0,IntPtr.Zero,IntPtr.Zero,out ctx));
            try { return List(ctx).Where(Physical).ToArray(); }
            finally { SCardReleaseContext(ctx); }
        }
        static string Choose(IntPtr ctx,string[] names) {
            // Inspect reader status first. No SELECTs are sent to resolve ambiguity.
            var states=names.Select(name=>new ReaderState{name=name,atr=new byte[36]}).ToArray();
            Check(SCardGetStatusChangeW(ctx,0,states,(uint)states.Length));
            var present=states.Where(s=>(s.events & 0x20)!=0).ToArray();
            var known=present.Where(s=>Hex(s.atr.Take((int)s.atrLength).ToArray())==
                "3BFC9600008131FE455432433134504A3431389000F6").ToArray();
            if(known.Length==1)return known[0].name;
            if(present.Length==0)Check(0x8010000C);
            if(present.Length!=1)throw new InvalidOperationException("多张卡已插入，请指定读卡器");
            string nameOnly=present[0].name.ToLowerInvariant();
            if(nameOnly.Contains("canokey")||nameOnly.Contains("yubikey"))
                throw new InvalidOperationException("请插入已安装 CyberDice 的智能卡");
            return present[0].name;
        }
        public Card(string reader) {
            try {
                Check(SCardEstablishContext(0,IntPtr.Zero,IntPtr.Zero,out context));
                var names=List(context).Where(Physical).Where(r=>String.IsNullOrEmpty(reader)||String.Equals(r,reader,StringComparison.OrdinalIgnoreCase)).ToArray();
                if(names.Length==0) throw new InvalidOperationException("找不到指定的实体读卡器");
                Reader=String.IsNullOrEmpty(reader)?Choose(context,names):names[0];
                IntPtr h;uint protocol;
                Check(SCardConnectW(context,Reader,2,3,out h,out protocol));
                handle=h; pci.protocol=protocol; pci.size=8;
                Check(SCardBeginTransaction(handle));
                owned=true;
                Exchange(new byte[]{0,0xA4,4,0,9,0xF0,0x43,0x59,0x42,0x45,0x52,0x44,0x49,1},0);
                if(Hex(Exchange(new byte[]{0x80,0x10,0,0,8},8))!=Info)
                    throw new InvalidOperationException("卡端版本不匹配或未启用 ALG_TRNG");
            } catch { Dispose(); throw; }
        }
        byte[] Exchange(byte[] cmd,int expected) {
            byte[] reply=new byte[258];
            uint n=(uint)reply.Length;
            Check(SCardTransmit(handle,ref pci,cmd,(uint)cmd.Length,IntPtr.Zero,reply,ref n));
            if(n<2) throw new InvalidOperationException("智能卡响应不完整");
            int sw=(reply[n-2]<<8)|reply[n-1];
            if(sw==0x6A82) throw new InvalidOperationException("此卡未安装 CyberDice  ·  6A82");
            if(sw!=0x9000) throw new InvalidOperationException("卡端指令失败  ·  SW "+sw.ToString("X4"));
            if(n!=expected+2) throw new InvalidOperationException("卡端返回长度异常");
            Array.Resize(ref reply,expected);
            return reply;
        }
        public byte[] Read(int length) {
            if(length<1||length>240) throw new ArgumentOutOfRangeException("length");
            Requests++;
            return Exchange(new byte[]{0x80,0x20,0,0,(byte)length},length);
        }
        public byte[] Roll(int sides,int count) {
            if(sides<2||sides>32767||count<1||count>120) throw new ArgumentOutOfRangeException();
            Requests++;
            return Exchange(new byte[]{0x80,0x30,(byte)(sides>>8),(byte)sides,(byte)(2*count)},2*count);
        }
        public void Dispose() {
            if(owned) { SCardEndTransaction(handle,0); owned=false; }
            if(handle!=IntPtr.Zero) { SCardDisconnect(handle,0); handle=IntPtr.Zero; }
            if(context!=IntPtr.Zero) { SCardReleaseContext(context); context=IntPtr.Zero; }
        }
    }
}
