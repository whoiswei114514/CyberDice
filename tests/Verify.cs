// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Globalization;
using System.Threading;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media.Media3D;
using V=System.Windows.Media.Media3D.Vector3D;

class Verify {
    static readonly BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static T Get<T>(object obj,string field) {
        return (T)obj.GetType().GetField(field,Hidden|BindingFlags.Public).GetValue(obj);
    }
    static void Require(bool yes,int n,string msg) { if(!yes) throw new Exception("D"+n+" "+msg); }
    static double Measure(object mesh,int n) {
        V[] pts=Get<V[]>(mesh,"Points");
        var faces=Get<int[][]>(mesh,"Faces");
        Require(faces.Length==n,n,"face count");
        Require(Get<int[]>(mesh,"Labels").OrderBy(i=>i).SequenceEqual(Enumerable.Range(1,n)),n,"labels");
        var edges=new HashSet<int>();
        var areas=new List<double>();
        foreach(var face in faces) {
            Require(face.Length>=3 && face.Distinct().Count()==face.Length,n,"degenerate polygon");
            V sum=new V();
            for(int i=0;i<face.Length;i++) {
                int a=face[i],b=face[(i+1)%face.Length];
                Require(edges.Add(a*pts.Length+b),n,"duplicate edge");
                sum+=V.CrossProduct(pts[a],pts[b]);
            }
            areas.Add(sum.Length/2);
            sum.Normalize();
            var h=V.DotProduct(pts[face[0]],sum);
            Require(h>0 && face.All(i=>Math.Abs(V.DotProduct(pts[i],sum)-h)<1e-10),n,"orientation or planarity");
            Require(pts.All(p=>V.DotProduct(p,sum)<=h+1e-10),n,"convexity");
        }
        Require(edges.All(e=>edges.Contains(e%pts.Length*pts.Length+e/pts.Length)),n,"open seam");
        Require(pts.Length-edges.Count/2+n==2,n,"Euler");
        double delta=areas.Max()/areas.Min()-1;
        Require(delta<1e-9,n,"unequal areas: "+delta);
        return delta;
    }
    [STAThread] static void Main() {
        CultureInfo.DefaultThreadCurrentCulture=CultureInfo.InvariantCulture;
        var app=Assembly.LoadFrom(Path.GetFullPath("CyberDice.exe"));
        Require(!File.Exists(Path.Combine("source","desktop","Voronoi.bin")),0,"precomputed geometry file remains");
        Require(!app.GetManifestResourceNames().Contains("Voronoi.bin"),0,"precomputed geometry embedded");
        foreach(string name in new[]{"Shapes.txt","Main.xaml"}) {
            using(var stream=app.GetManifestResourceStream(name))
            using(var data=new MemoryStream()) {
                stream.CopyTo(data);
                if(!data.ToArray().SequenceEqual(File.ReadAllBytes("source/desktop/"+name))) throw new Exception(name);
            }
        }
        var model=app.GetType("CyberDice.Mesh");
        var stage=Activator.CreateInstance(app.GetType("CyberDice.Stage"));
        var show=stage.GetType().GetMethod("Show");
        var size=stage.GetType().GetMethod("LabelSize",Hidden);
        double worst=0,minSize=100,offset=0;
        int worstN=0,count=0;
        for(int n=4;n<=256;n++) {
            var choices=(object[])model.GetMethod("For").Invoke(null,new object[]{n,CancellationToken.None});
            var active=choices[0];
            double diff=Measure(active,n);
            foreach(var extra in choices.Skip(1))
                if(Get<bool>(extra,"Voronoi")) Measure(extra,n);
            if(n==50||n==100) {
                var cells=Get<int[][]>(active,"Faces");
                Require(cells.Count(c=>c.Length==5)==12 && cells.Count(c=>c.Length==6)==n-12,n,"face mix");
            }
            if(diff>worst) {worst=diff;worstN=n;}
            if(new[]{4,10,20,24,50,100,256}.Contains(n))
                Console.WriteLine("D{0} max/min - 1 = {1:E4}",n,diff);
            var centers=Get<V[]>(active,"Centers");
            var pts=Get<V[]>(active,"Points");
            var faces=Get<int[][]>(active,"Faces");
            var labels=Get<int[]>(active,"Labels");
            bool fitted=Get<bool>(active,"Voronoi");
            for(int i=0;i<n;i++) {
                show.Invoke(stage,new object[]{active,labels[i],false});
                Require(Get<int>(stage,"target")==i,n,"target");
                Matrix3D m=Matrix3D.Identity;
                m.Rotate(Get<Quaternion>(stage,"pose"));
                Func<V,Point> project=p=>{
                    V q=m.Transform(p);
                    double r=(444*.352)*(fitted?1.10:1.04)/(1-(fitted?0:q.Z/6));
                    return new Point(r*q.X,-r*q.Y);
                };
                Point mid=project(centers[i]);
                if(fitted) offset=Math.Max(offset,((Vector)mid).Length);
                var poly=faces[i].Select(j=>project(pts[j])).ToArray();
                double fs=(double)size.Invoke(null,new object[]{poly,mid,labels[i].ToString().Length});
                Require(fs>=9,n,"hidden result "+labels[i]+" font size "+fs);
                minSize=Math.Min(minSize,fs);
                count++;
            }
        }
        Console.WriteLine("253 defaults, peak area spread {0:E5} at D{1}, {2} targets, smallest font {3:F2} DIP, center offset <= {4:E3} DIP",worst,worstN,count,minSize,offset);
        Require(offset<1e-6,0,"off center");
    }
}
