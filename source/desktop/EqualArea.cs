// SPDX-License-Identifier: LicenseRef-MITNC-1.1
// Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using V = System.Windows.Media.Media3D.Vector3D;

namespace CyberDice {
    // Intersect the half-spaces p[i] . x <= h[i]. At unit support, radial
    // projection of their faces gives the ordinary spherical Voronoi cells.
    sealed class EqualArea {
        readonly int n;
        readonly CancellationToken cancel;
        readonly V[] p;
        readonly double[] h;
        readonly Corner[] bufferA, bufferB;
        readonly V[] polygon;

        struct Corner {
            public double X, Y;
            public int Neighbor; // plane bounding the incoming edge
            public Corner(double x,double y,int neighbor) {
                X=x; Y=y; Neighbor=neighbor;
            }
        }
        public EqualArea(int sides,CancellationToken token) {
            n=sides;
            cancel=token;
            p=new V[n];
            h=Enumerable.Repeat(1.0,n).ToArray();
            bufferA=new Corner[n+4];
            bufferB=new Corner[n+4];
            polygon=new V[n+4];
        }
        static V Unit(V a) { return a/a.Length; }
        void Spread(int phase) {
            if(n==24) {
                // Rotations of a snub-cube vertex give 24 congruent pentagons.
                double t=1.839286755214161;
                int i=0;
                for(int sign=-1;sign<=1;sign+=2)
                for(int x=-1;x<=1;x+=2)
                for(int y=-1;y<=1;y+=2) {
                    V v=Unit(new V(x,y*(sign>0?t:1/t),x*y*sign*(sign>0?1/t:t)));
                    for(int k=0;k<3;k++) {
                        p[i++]=v;
                        v=new V(v.Z,v.X,v.Y);
                    }
                }
                return;
            }
            // Golden-angle spiral, with deterministic perturbations for retries.
            double step=Math.PI*(3-Math.Sqrt(5));
            for(int i=0;i<n;i++) {
                double z=1-(2.0*i+1)/n, r=Math.Sqrt(1-z*z);
                p[i]=new V(r*Math.Cos(i*step),r*Math.Sin(i*step),z);
                if(phase!=0) {
                    double t=phase*15.671, a=(3*i+1)*t;
                    p[i]=Unit(p[i]+new V(Math.Sin(a),Math.Sin(a+t),Math.Sin(a+2*t))*(.65/Math.Sqrt(n)));
                }
                h[i]=1;
            }
            // Damped inverse-cube repulsion, projected onto each tangent plane.
            var force=new V[n];
            var velocity=new V[n];
            for(int it=0;it<100;it++) {
                cancel.ThrowIfCancellationRequested();
                Array.Clear(force,0,n);
                for(int i=0;i<n;i++) for(int j=0;j<i;j++) {
                    V d=p[i]-p[j];
                    double q=d.LengthSquared;
                    V f=d/(q*q);
                    force[i]+=f;
                    force[j]-=f;
                }
                for(int i=0;i<n;i++) {
                    V v=velocity[i]*.82+force[i]*(9.0/(n*n));
                    v-=p[i]*V.DotProduct(v,p[i]);
                    if(v.LengthSquared>.20/n) v=Unit(v)*Math.Sqrt(.20/n);
                    p[i]=Unit(p[i]+v);
                    velocity[i]=v;
                }
            }
        }
        // Clip in the plane's own orthonormal basis. Each cut adds at most
        // one vertex, so the two work buffers can be reused for every face.
        int Cell(int i,out Corner[] corners) {
            V normal=p[i], origin=normal*h[i];
            V u=Unit(Math.Abs(normal.Z)<.8 ? new V(-normal.Y,normal.X,0) : new V(0,-normal.Z,normal.Y));
            V v=V.CrossProduct(normal,u);
            Corner[] a=bufferA, b=bufferB;
            a[0]=new Corner(-8,-8,-1); a[1]=new Corner(8,-8,-1);
            a[2]=new Corner(8,8,-1); a[3]=new Corner(-8,8,-1);
            int count=4;
            double radius2=128;
            for(int j=0;j<n;j++) {
                if(i==j) continue;
                double cos=V.DotProduct(normal,p[j]), cut=h[j]-cos*h[i];
                if(cut>0 && cut*cut>radius2*(1-cos*cos)+1e-13) continue;
                double x=V.DotProduct(u,p[j]), y=V.DotProduct(v,p[j]);
                int next=0;
                Corner prev=a[count-1];
                double s=cut-x*prev.X-y*prev.Y;
                for(int k=0;k<count;k++) {
                    Corner curr=a[k];
                    double t=cut-x*curr.X-y*curr.Y;
                    if((s>=0)!=(t>=0)) {
                        double f=s/(s-t);
                        b[next++]=new Corner(prev.X+f*(curr.X-prev.X),prev.Y+f*(curr.Y-prev.Y),
                            s>=0 ? curr.Neighbor : j);
                    }
                    if(t>=0) b[next++]=curr;
                    prev=curr;
                    s=t;
                }
                if(next<3) throw new ArithmeticException("泰森分区为空");
                Corner[] swap=a; a=b; b=swap;
                count=next;
                radius2=0;
                for(int k=0;k<count;k++) radius2=Math.Max(radius2,a[k].X*a[k].X+a[k].Y*a[k].Y);
            }
            for(int k=0;k<count;k++) {
                if(a[k].Neighbor<0) throw new ArithmeticException("泰森分区未闭合");
                polygon[k]=origin+u*a[k].X+v*a[k].Y;
            }
            corners=a;
            return count;
        }

        void Relax() {
            V[] next=new V[n];
            for(int it=0;it<10;it++) {
                cancel.ThrowIfCancellationRequested();
                for(int i=0;i<n;i++) {
                    Corner[] cell;
                    int count=Cell(i,out cell);
                    V a=Unit(polygon[count-1]),moment=new V(),neighbors=new V();
                    for(int k=0;k<count;k++) {
                        V b=Unit(polygon[k]), axis=V.CrossProduct(a,b);
                        double length=axis.Length;
                        if(length>1e-14) moment+=axis*(Math.Atan2(length,V.DotProduct(a,b))/length);
                        neighbors+=p[cell[k].Neighbor];
                        a=b;
                    }
                    next[i]=Unit(moment);
                    // A short edge has very little influence on the centroid.
                    // Give its neighbor a vote too, so corners don't nearly merge.
                    if(it>=6 && n>=16)
                        next[i]=Unit(next[i]*.6+Unit(neighbors)*.4);
                }
                Array.Copy(next,p,n);
            }
            // Equal areas require sum(area[i] * normal[i]) == 0.
            for(int it=0;it<48;it++) {
                V sum=new V();
                for(int i=0;i<n;i++) sum+=p[i];
                if(sum.Length<3e-14) return;
                for(int i=0;i<n;i++) p[i]=Unit(p[i]-sum/n);
            }
        }
        // Solve J dh = target - area with partial pivoting. The order is
        // bounded by Mesh.MaxFitted; all work stays in the background task.
        void Solve(double[][] rows,double[] rhs) {
            for(int k=0;k<n;k++) {
                cancel.ThrowIfCancellationRequested();
                int pivot=k;
                for(int i=k+1;i<n;i++) if(Math.Abs(rows[i][k])>Math.Abs(rows[pivot][k])) pivot=i;
                double[] row=rows[pivot]; rows[pivot]=rows[k]; rows[k]=row;
                double val=rhs[pivot]; rhs[pivot]=rhs[k]; rhs[k]=val;
                if(Math.Abs(row[k])<1e-13) throw new ArithmeticException("分区面积方程退化");
                for(int i=k+1;i<n;i++) {
                    double[] other=rows[i];
                    double factor=other[k]/row[k];
                    for(int j=k+1;j<n;j++) other[j]-=factor*row[j];
                    rhs[i]-=factor*val;
                }
            }
            for(int i=n-1;i>=0;i--) {
                for(int j=i+1;j<n;j++) rhs[i]-=rows[i][j]*rhs[j];
                rhs[i]/=rows[i][i];
                h[i]+=rhs[i];
                if(!(h[i]>0)) throw new ArithmeticException("支撑平面越界");
            }
        }
        void Equalize() {
            var jac=new double[n][];
            for(int i=0;i<n;i++) jac[i]=new double[n];
            var area=new double[n];
            double target=0;
            for(int it=0;it<12;it++) {
                cancel.ThrowIfCancellationRequested();
                for(int i=0;i<n;i++) {
                    Corner[] cell;
                    int count=Cell(i,out cell);
                    // Remove the three null modes (translation of the solid).
                    for(int j=0;j<n;j++) jac[i][j]=-V.DotProduct(p[i],p[j])/n;
                    double sum=0;
                    int prev=count-1;
                    for(int k=0;k<count;k++) {
                        sum+=cell[prev].X*cell[k].Y-cell[prev].Y*cell[k].X;
                        int j=cell[k].Neighbor;
                        double length=(polygon[k]-polygon[prev]).Length;
                        if(length>1e-14) {
                            // Moving j by dh moves the shared edge by dh/sin(theta).
                            double cos=V.DotProduct(p[i],p[j]), w=length/Math.Sqrt(1-cos*cos);
                            jac[i][j]+=w;
                            jac[i][i]-=w*cos;
                        }
                        prev=k;
                    }
                    area[i]=.5*sum;
                }
                if(it==0) target=area.Average();
                double peak=0;
                for(int i=0;i<n;i++) {
                    area[i]=target-area[i];
                    peak=Math.Max(peak,Math.Abs(area[i]));
                }
                if(peak<target*4e-13) return;
                Solve(jac,area);
            }
            throw new ArithmeticException("等面积拟合未收敛");
        }
        Mesh Assemble(out double score) {
            var points=new List<V>();
            var faces=new int[n][];
            double radius=0, shortest=Double.MaxValue, sum=0, squares=0;
            int edges=0;
            for(int i=0;i<n;i++) {
                cancel.ThrowIfCancellationRequested();
                Corner[] corners;
                int count=Cell(i,out corners);
                var face=new List<int>(count);
                for(int k=0;k<count;k++) {
                    V x=polygon[k];
                    int id=0;
                    while(id<points.Count && (points[id]-x).LengthSquared>1e-18) id++;
                    if(id==points.Count) {
                        points.Add(x);
                        radius=Math.Max(radius,x.Length);
                    }
                    if(!face.Contains(id)) face.Add(id);
                }
                if(face.Count<3) throw new ArithmeticException("面顶点不足");
                faces[i]=face.ToArray();
                int prev=face[face.Count-1];
                foreach(int id in face) {
                    double length=(points[id]-points[prev]).Length;
                    shortest=Math.Min(shortest,length);
                    sum+=length;
                    squares+=length*length;
                    edges++;
                    prev=id;
                }
            }
            if(points.Count+n!=edges/2+2) throw new ArithmeticException("模型接缝不匹配");
            score=Math.Min(.6,shortest*edges/sum)-Math.Sqrt(Math.Max(0,squares*edges/(sum*sum)-1));
            var mesh=new Mesh("等面积泰森多面体",points.Select(x=>x/radius).ToArray(),faces,n){Voronoi=true};
            if(!(mesh.AreaRatio<=1+1e-9)) throw new ArithmeticException("骰面面积误差过大");
            return mesh;
        }
        public Mesh Generate() {
            Mesh best=null;
            double bestScore=Double.NegativeInfinity;
            for(int phase=0;phase<4;phase++) {
                try {
                    Spread(phase);
                    if(n!=24) Relax();
                    Equalize();
                    double score;
                    Mesh mesh=Assemble(out score);
                    if(score>bestScore) { best=mesh; bestScore=score; }
                    if(score>.09) break;
                } catch(ArithmeticException) {
                    if(phase==3 && best==null) throw;
                }
            }
            return best;
        }
    }
}
