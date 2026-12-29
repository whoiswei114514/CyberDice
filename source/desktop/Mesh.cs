// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using V = System.Windows.Media.Media3D.Vector3D;

namespace CyberDice {
    sealed class Mesh {
        public string Name;
        public V[] Points,Normals,Centers;
        public double AreaRatio {get; private set;}
        public int[][] Faces;
        public int[] Labels;
        public int Sides;
        public bool Voronoi;
        public const int MaxFitted=256;
        static readonly Mesh[] fitted=new Mesh[MaxFitted+1];
        public override string ToString(){ return Name; }
        static readonly List<Mesh> models=Load();
        static List<Mesh> Load() {
            List<Mesh> catalog=new List<Mesh>();
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Shapes.txt"))
            using(var file=new StreamReader(stream)) {
                string line;
                while((line=file.ReadLine())!=null) {
                    var fields=line.Split('|');
                    var points=fields[1].Split(';').Select(x=>{
                        var xyz=x.Split(',').Select(Double.Parse).ToArray();
                        return new V(xyz[0],xyz[1],xyz[2]);
                    }).ToArray();
                    var faces=fields[2].Split(';').Select(f=>f.Split(',').Select(Int32.Parse).ToArray()).ToArray();
                    catalog.Add(new Mesh(fields[0],points,faces,faces.Length));
                }
            }
            return catalog;
        }
        Mesh(string name,V[] pts,int[][] faces,int sides) {
            Name=name; Points=pts; Faces=faces; Sides=sides;
            Normals=new V[faces.Length]; Centers=new V[faces.Length]; Labels=new int[faces.Length];
            double smallest=Double.PositiveInfinity,largest=0;
            for(int i=0;i<faces.Length;i++) {
                int[] f=faces[i];
                // A mean of vertices pulls the label toward short edges. Weight
                // each triangle's centroid by its area on the actual flat face.
                V a=pts[f[0]],normal=new V(),moment=new V();
                double weight=0;
                for(int j=1;j<f.Length-1;j++) {
                    V b=pts[f[j]],c=pts[f[j+1]];
                    V cross=V.CrossProduct(b-a,c-a);
                    double twiceArea=cross.Length;
                    moment+=(a+b+c)*twiceArea;
                    weight+=twiceArea;
                    normal+=cross;
                }
                if(!(weight>0)) throw new InvalidDataException("多面体包含无效面");
                Centers[i]=moment/(3*weight);
                normal.Normalize();
                Normals[i]=V.DotProduct(normal,Centers[i])<0?-normal:normal;
                if(sides>3 || i<sides) {
                    smallest=Math.Min(smallest,weight);
                    largest=Math.Max(largest,weight);
                }
            }
            AreaRatio=largest/smallest;
            if(sides==2 || sides==3) {
                for(int i=0;i<sides;i++) Labels[i]=i+1;
                return;
            }
            // Put complementary numbers on opposite faces when the solid has them.
            int next=1;
            for(int i=0;i<faces.Length;i++) {
                if(Labels[i]!=0) continue;
                int opposite=Array.FindIndex(Normals,v=>V.DotProduct(v,Normals[i])<-.999999);
                if(opposite<0 || Labels[opposite]!=0) {
                    Labels=Enumerable.Range(1,faces.Length).ToArray(); break;
                }
                Labels[i]=next; Labels[opposite]=faces.Length+1-next++;
            }
        }
        public static Mesh[] For(int n) {
            if(n>MaxFitted) {
                Mesh sample=Sphere(100);
                return new[]{new Mesh("球形示意 · 100 面",sample.Points,sample.Faces,n){Voronoi=true}};
            }
            if(n<=3) return new[]{Prism(n)};
            var match=models.Where(m=>m.Sides==n).ToList();
            // Keep the familiar isohedral dice. Offer the Voronoi construction
            // first for mixed-area Archimedean solids and arbitrary inputs.
            bool classic=new[]{4,6,8,10,12,20,24,30}.Contains(n);
            if(!classic) match.Insert(0,Sphere(n));
            else if(n==10||n==24||n==30) match.Add(Sphere(n));
            if(n<=36 && match.Count==1 && match[0].Voronoi)
                match.Add(Prism(n));
            return match.ToArray();
        }
        static Mesh Prism(int n) {
            bool prism=n<=3 || n%2==1;
            int k=n==2?48:n==3?3:prism?n-2:n/2;
            var p=new List<V>();
            var f=new List<int[]>();
            for(int i=0;i<k;i++) {
                double a=2*Math.PI*i/k;
                p.Add(new V(Math.Cos(a),Math.Sin(a),prism?n==2?.115:.68:0));
            }
            if(prism) {
                var top=Enumerable.Range(0,k).ToArray();
                p.AddRange(p.Select(v=>new V(v.X,v.Y,-v.Z)).ToArray());
                var bottom=top.Select(i=>i+k).ToArray();
                if(n==2) { f.Add(top);f.Add(bottom); }
                for(int i=0;i<k;i++) f.Add(new[]{i,(i+1)%k,(i+1)%k+k,i+k});
                if(n!=2) {f.Add(top);f.Add(bottom);}
            } else {
                p.Add(new V(0,0,1));p.Add(new V(0,0,-1));
                for(int i=0;i<k;i++) {
                    f.Add(new[]{k,i,(i+1)%k});
                    f.Add(new[]{k+1,i,(i+1)%k});
                }
            }
            double radius=p.Max(v=>v.Length);
            return new Mesh(n==2?"硬币 · 两面":n==3?"三棱柱 · 侧面":k+(prism?" 棱柱":" 角双锥"),p.Select(v=>v/radius).ToArray(),f.ToArray(),n);
        }
        // Baked by voronoi.py. All neighboring polygons reuse the same vertices.
        static Mesh Sphere(int n) {
            if(fitted[n]!=null) return fitted[n];
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Voronoi.bin"))
            using(var reader=new BinaryReader(stream)) {
                for(int k=4;k<n;k++) stream.Seek(reader.ReadUInt32(),SeekOrigin.Current);
                reader.ReadUInt32();
                if(reader.ReadUInt16()!=n) throw new InvalidDataException("多面体数据不匹配");
                V[] vertices=new V[reader.ReadUInt16()];
                for(int i=0;i<vertices.Length;i++)
                    vertices[i]=new V(reader.ReadDouble(),reader.ReadDouble(),reader.ReadDouble());
                int[][] faces=new int[n][];
                for(int i=0;i<n;i++){
                    faces[i]=new int[reader.ReadByte()];
                    for(int j=0;j<faces[i].Length;j++)faces[i][j]=reader.ReadUInt16();
                }
                return fitted[n]=new Mesh("等面积泰森多面体",vertices,faces,n){Voronoi=true};
            }
        }
    }
}
