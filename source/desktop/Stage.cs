// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using V = System.Windows.Media.Media3D.Vector3D;
using Q = System.Windows.Media.Media3D.Quaternion;

namespace CyberDice {
    sealed class Stage : FrameworkElement {
        Mesh shape;
        int target,value;
        Q pose=Q.Identity,origin,dest;
        readonly Stopwatch watch=new Stopwatch();
        Point previous;
        static readonly V X=new V(1,0,0), Y=new V(0,1,0), Z=new V(0,0,1);
        static readonly Typeface Font=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        static readonly V light=new V(-.48,.71,.52);
        bool spinning;
        public Stage() {
            ClipToBounds=true;
            Cursor=Cursors.Hand;
            MouseLeftButtonDown+=(s,e)=>{
                if(spinning) return;
                previous=e.GetPosition(this);CaptureMouse();
            };
            MouseMove+=(s,e)=>{
                if(!IsMouseCaptured) return;
                var p=e.GetPosition(this);
                pose=new Q(X,(p.Y-previous.Y)*.52)*new Q(Y,(p.X-previous.X)*.52)*pose;
                pose.Normalize();previous=p;InvalidateVisual();
            };
            MouseLeftButtonUp+=(s,e)=>ReleaseMouseCapture();
            Unloaded+=(s,e)=>Stop();
        }
        public void Show(Mesh model,int number,bool animate) {
            Stop();
            shape=model;
            value=number;
            int label=shape.Sides>Mesh.MaxFitted?1:number;
            target=Array.IndexOf(shape.Labels,label);
            if(target<0) target=0;
            // An irregular face's normal need not pass through its centroid.
            bool centered=shape.Voronoi || shape.Sides>=48;
            V direction=centered?shape.Centers[target]:shape.Normals[target];
            V axis=V.CrossProduct(direction,Z);
            Q align=new Q(axis.Length<1e-12?X:axis,V.AngleBetween(direction,Z));
            Matrix3D m=Matrix3D.Identity;m.Rotate(align);
            V first=m.Transform(shape.Points[shape.Faces[target][0]]-shape.Centers[target]);
            double twist=90-Math.Atan2(first.Y,first.X)*180/Math.PI;
            int k=shape.Faces[target].Length;
            if(k==4) twist+=45;
            bool box=shape.Sides==6;
            dest=new Q(Z,twist)*align;
            if(!centered)
                dest=new Q(Z,-8)*new Q(X,box?23:shape.Sides==4?36:9)*new Q(Y,box?-30:shape.Sides==4?-24:-11)*dest;
            if(animate && SystemParameters.ClientAreaAnimation) {
                spinning=true;origin=pose;watch.Restart();
                CompositionTarget.Rendering+=Tick;
            } else pose=dest;
            InvalidateVisual();
        }
        public void Stop() {
            if(spinning) CompositionTarget.Rendering-=Tick;
            spinning=false;
            if(IsMouseCaptured) ReleaseMouseCapture();
        }
        void Tick(object s,EventArgs e) {
            double t=Math.Min(1,watch.Elapsed.TotalMilliseconds/760.0);
            double f=1-Math.Pow(1-t,2.35);
            pose=new Q(Y,360*f)*new Q(X,-360*f)*Q.Slerp(origin,dest,f);
            if(t>=1) {Stop();pose=dest;}
            InvalidateVisual();
        }
        static SolidColorBrush Ink(byte alpha,byte r,byte g,byte b) {return new SolidColorBrush(Color.FromArgb(alpha,r,g,b));}
        static void Halo(DrawingContext dc,Point center,double rx,double ry,Color color) {
            var halo=new RadialGradientBrush(color,Color.FromArgb(0,color.R,color.G,color.B));
            dc.DrawEllipse(halo,null,center,rx,ry);
        }
        static void Field(DrawingContext dc,Point c,double r) {
            Halo(dc,c,r*1.84,r*1.48,Color.FromArgb(114,70,65,201));
            var hair=new Pen(Ink(45,144,153,255),.85);
            var faint=new Pen(Ink(26,144,153,255),.8);
            var accent=new Pen(Ink(168,173,177,255),1.2);
            dc.DrawEllipse(null,hair,c,r*1.18,r*1.18);
            dc.DrawEllipse(null,faint,c,r*1.30,r*1.30);
            for(int i=0;i<120;i++) {
                double a=i*Math.PI/60;
                Vector d=new Vector(Math.Cos(a),Math.Sin(a));
                dc.DrawLine(i%10==0?accent:hair,c+d*(r*1.23),c+d*(r*1.23+(i%10==0?7:2.5)));
            }
            dc.PushTransform(new RotateTransform(-21,c.X,c.Y));
            dc.DrawEllipse(null,hair,c,r*1.61,r*.76);
            foreach(double a in new[]{.24,2.74,3.42,5.61}) {
                Point dot=c+new Vector(r*1.61*Math.Cos(a),r*.76*Math.Sin(a));
                Halo(dc,dot,10,10,Color.FromArgb(140,139,154,255));
                dc.DrawEllipse(Ink(245,209,217,255),null,dot,2.2,2.2);
            }
            dc.Pop();
            for(int i=1;i<150;i++) {
                double x=Math.Sin(i*43.22)*342, y=Math.Cos(i*i*8.27)*236;
                Point p=c+new Vector(x,y);
                if((p-c).Length<r*1.01)continue;
                if(i%19==0) {
                    dc.DrawLine(accent,p-new Vector(0,3.6),p+new Vector(0,3.6));
                    dc.DrawLine(accent,p-new Vector(3.6,0),p+new Vector(3.6,0));
                } else dc.DrawEllipse(Ink((byte)(35+i%91),176,184,255),null,p,.85,.85);
            }
        }
        static StreamGeometry Polygon(Point[] points,Point center,double scale) {
            StreamGeometry g=new StreamGeometry();
            using(var path=g.Open()) {
                path.BeginFigure(center+(points[0]-center)*scale,true,true);
                for(int i=1;i<points.Length;i++)path.LineTo(center+(points[i]-center)*scale,true,true);
            }
            g.Freeze();return g;
        }
        static Color Facet(double t) {
            t=Math.Min(1,Math.Max(0,t));
            return Color.FromRgb((byte)(23+117*t),(byte)(26+110*t),(byte)(74+181*t));
        }
        static double LabelSize(Point[] polygon,Point center,int digits) {
            // Fit an upright digit box against every edge, including diagonals.
            // Half-width and half-height include a small margin around the ink.
            double size=92;
            Point a=polygon[polygon.Length-1];
            foreach(Point b in polygon) {
                Vector edge=b-a;
                double support=.31*digits*Math.Abs(edge.Y)+.42*Math.Abs(edge.X);
                if(support>0) size=Math.Min(size,Math.Abs(Vector.CrossProduct(edge,center-a))/support);
                a=b;
            }
            return size;
        }
        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth,h=ActualHeight;
            if(w<10||h<10||shape==null) return;
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
            Point center=new Point(w/2,h*.49);
            double r=Math.Min(w*.256,h*.352);
            Field(dc,center,r);
            Halo(dc,center+new Vector(0,r*1.03),r*.76,r*.1,Color.FromArgb(182,6,6,20));
            if(spinning) r*=1-.13*Math.Sin(Math.PI*Math.Min(1,watch.Elapsed.TotalMilliseconds/760));
            Matrix3D rotation=Matrix3D.Identity;rotation.Rotate(pose);
            V[] pts=shape.Points.Select(p=>rotation.Transform(p)).ToArray();
            // Parallel projection keeps the near faces of a spherical die from
            // being disproportionately magnified. Use the same camera for culling.
            double perspective=shape.Voronoi?0:1.0/6;
            double radius=r*(shape.Sides==6?1.11:shape.Voronoi?1.10:1.04);
            Func<V,Point> project=p=>center+new Vector(p.X,-p.Y)*(radius/(1-perspective*p.Z));
            Point[] screen=pts.Select(project).ToArray();
            bool schematic=shape.Sides>Mesh.MaxFitted;
            for(int i=0;i<shape.Faces.Length;i++) {
                V normal=rotation.Transform(shape.Normals[i]);
                var f=shape.Faces[i];
                double front=normal.Z-perspective*V.DotProduct(normal,pts[f[0]]);
                if(front<=0)continue;
                var p=f.Select(j=>screen[j]).ToArray();
                Point mid=project(rotation.Transform(shape.Centers[i]));
                bool active=(i==target && !spinning && !schematic);
                double shine=.36+.51*V.DotProduct(normal,light)+.055*Math.Sin(72*i);
                if(active) shine=.82;
                var fill=new LinearGradientBrush(Facet(shine+.15),Facet(shine-.28),new Point(.18,0),new Point(.74,1));
                var edge=active && shape.Voronoi
                    ? new Pen(Ink(255,224,232,255),2)
                    : new Pen(Ink((byte)(110+120*front),183,199,255),shape.Sides>=50?.96:1.55);
                edge.LineJoin=PenLineJoin.Round;
                var polygon=Polygon(p,mid,1);
                dc.DrawGeometry(fill,edge,polygon);
                if(shape.Faces.Length<=48 && front>.08) {
                    dc.DrawGeometry(null,new Pen(Ink(98,33,33,113),1.8),Polygon(p,mid,.962));
                    dc.DrawGeometry(null,new Pen(Ink(active?(byte)130:(byte)56,213,228,255),.9),Polygon(p,mid,.928));
                }
                if(front<.12 || shape.Labels[i]==0 || schematic || (spinning&&shape.Sides>48))continue;
                string text=shape.Labels[i].ToString();
                double size=LabelSize(p,mid,text.Length);
                if(!active)size*=.70;
                if(size<9)continue;
                var label=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,Font,
                    size,active?Brushes.White:Ink((byte)Math.Min(228,80+front*175),210,222,255),VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.PushClip(polygon);
                dc.DrawText(label,new Point(mid.X-label.Width/2,mid.Y-label.Height-label.OverhangAfter+label.Extent/2));
                dc.Pop();
            }
            if(schematic) {
                Halo(dc,center,r*.83,r*.53,Color.FromArgb(251,18,17,68));
                var t=new FormattedText(value.ToString(),CultureInfo.InvariantCulture,FlowDirection.LeftToRight,Font,Math.Min(52,300/value.ToString().Length),Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(t,new Point(center.X-t.Width/2,center.Y-t.Height/2));
            }
        }
    }
}
