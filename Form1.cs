using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace SBO
{
    // len kvoli progressbaru a workerthreadovaniu
    public interface IProgressCallback 
    {
        bool Stop();
        void StepTo(int val);
        void Done(DataTable dt);
    }




    public partial class Rez : System.Windows.Forms.Form, IProgressCallback
    {
        public System.Data.DataTable dtO;
        public System.Data.DataSet ds;
        CutOptimizer co;
        public double waste;
        public double total;
        public bool bOK = false;
        public bool bStop = false;
        public int what = 3;

        object[] ReverseOrder(object[] o)
        {
            object[] ret = new object[o.Length];
            int b = 0;
            for (int a = o.Length - 1; a >= 0; a--)
                ret[b++] = o[a];
            return ret;
        }


        public Rez()
        {
            InitializeComponent();
            this.what = 3;
            ds = new System.Data.DataSet("matds");
            switch (what)
            {
                case 1: rTrace.Checked = true; break;
                //case 2: rTabu.Checked = true; break;
                case 3: rTile.Checked = true; break;
            }
            
        }

        public Rez(System.Data.DataSet dss,double cutWidth, double trimL,
                                double trimR, double trimU, double trimB,
                                double minRetL, int nIter, bool bTrEn, bool bTaEn, bool bTiEn, int what)
        {
            InitializeComponent();

            ds = dss;

            this.nuIter.Value = nIter;
            this.nuMinHskl.Value = (Decimal)minRetL;
            this.nuOrezD.Value = (Decimal)trimB;
            this.nuOrezL.Value = (Decimal)trimL;
            this.nuOrezP.Value = (Decimal)trimR;
            this.nuOrezH.Value = (Decimal)trimU;
            this.nuSirkaRezu.Value = (Decimal)cutWidth;

            //this.gOpt.Controls.Add(this.rTrace);
            //this.gOpt.Controls.Add(this.rTile);
            //this.gOpt.Controls.Add(this.rTabu);

            this.what = what;

            switch (what)
            {
                case 1: rTrace.Checked = true; break;
                //case 2: rTabu.Checked = true; break;
                case 3: rTile.Checked = true; break;
            }

        }

        




        public delegate void DoStepInvoker(int value);
        public delegate bool DoStopInvoker();
        public delegate void DoDoneInvoker(DataTable dt);

        public void DoStepTo(int val)
        {
            this.progressBar1.Value = val;
        }

        public void StepTo(int val)
        {
            Invoke(new DoStepInvoker(DoStepTo), val);
        }

        public bool Stop()
        {
            return (bool)Invoke(new DoStopInvoker(DoStop));
        }

        public bool DoStop()
        {
            
            return bStop;
        }



        public void Done(DataTable dt)
        {
            Invoke(new DoDoneInvoker(DoDone),  dt);
        }

        // nebyt workerthreadovania, tak to, co je vo vnutri DoDone
        // by bolo za volanim dtO = co.optimize() v b1_click()
        // okrem prvych dvoch riadkov, ovsem :)
        public void DoDone(DataTable dt)
        {
            this.progressBar1.Value = this.progressBar1.Maximum;
            button1.Enabled = true;
            //button2.Enabled = true;
            b1.Enabled = true;
            gOpt.Enabled = true;

            if (dt == null)
                return;

            dtO = new DataTable();

            for (int i = dt.Columns.Count - 1; i >= 0; i--)
            {
                dtO.Columns.Add(dt.Columns[i].ColumnName, dt.Columns[i].DataType);
            }

            dtO.BeginLoadData();


            foreach (DataRow dr in dt.Rows)
            {
                dtO.Rows.Add(ReverseOrder(dr.ItemArray));
            }

            dtO.EndLoadData();
            
            if (!PaintSolution())
                return;

            dGWv.DataSource = dtO;
            
            dGWp.DataSource = ds.Tables["Raws"];
            dGWz.DataSource = ds.Tables["LeftOvers"];
        }



        void StartOpt(object o)
        {
            // bez threadingu treba dat len to vyzelenene priradenie a nevymyslat
            // s Done (dtOpSort) v co.optimize()
            // a cele to priamo volat v b1_click()

            /*dtO =*/ co.optimize(ds, (double)nuSirkaRezu.Value, (double)nuOrezL.Value,
                            (double)nuOrezP.Value, (double)nuOrezH.Value, (double)nuOrezD.Value,
                            (double)nuMinHskl.Value, (int)(this.nuIter.Value), out waste, out total, o, what, cbZD.Checked, (double)nUDOd.Value, (double)nUDdo.Value);

        }

        // ok
        private void b1_Click(object sender, EventArgs e)
        {

            button1_Click(sender, e);
        }



        private void button1_Click(object sender, EventArgs e)
        {

            button1.Enabled = false;
            //button2.Enabled = false;
            b1.Enabled = false;
            gOpt.Enabled = false;

            bStop = false;


            string stri = sender.ToString();


              DataTable dtM;

            // vyrobi nahodny pripad podla parametrov z formulara
            if (ds == null || !stri.Contains("inak"))
            {


                //ds = new DataSet("ds");
                //ds.ReadXml("mat.xml");

                ds = new System.Data.DataSet("matds");
                ds.Tables.Add(new DataTable("Items"));
                ds.Tables.Add(new DataTable("Raws"));
                dtM = ds.Tables["Items"];
                dtM.Columns.Add("id", typeof(int));
                dtM.Columns.Add("length", typeof(double));
                dtM.Columns.Add("width", typeof(double));
                dtM = ds.Tables["Raws"];
                dtM.Columns.Add("id", typeof(int));
                dtM.Columns.Add("length", typeof(double));
                dtM.Columns.Add("width", typeof(double));
                Random rr = new Random();
                for (int aaa = 0; aaa < (int)nuBins.Value; aaa++)
                {

                    dtM.Rows.Add(new object[] { aaa + 1, ((double)nuBinsY.Value + rr.Next((int)nuBinsYr.Value)), ((double)nuBinsX.Value + rr.Next((int)nuBinsXr.Value)) });
                }
                dtM = ds.Tables["Items"].Clone();
                dtM.Rows.Clear();
                for (int aaa = 0; aaa < (int)nuItems.Value; aaa++)
                {

                    dtM.Rows.Add(new object[] { aaa + 1, ((double)nuItemsY.Value + rr.Next((int)nuItemsYr.Value)), ((double)nuItemsX.Value + rr.Next((int)nuItemsXr.Value)) });
                }

                System.Data.DataRow[] drr = dtM.Select("", "length DESC, width DESC");

                dtM = ds.Tables["Items"];
                dtM.BeginLoadData();
                for (int ind = 0; ind < drr.Length; ind++)
                {
                    dtM.Rows.Add(drr[ind].ItemArray);
                    dtM.Rows[ind]["id"] = ind + 1;
                }
                dtM.EndLoadData();



            }






            progressBar1.Minimum = 0;
            if (what!=1)
                progressBar1.Maximum = (int)(this.nuIter.Value);
            else
                progressBar1.Maximum = (int)(this.ds.Tables[0].Rows.Count+1);

            co = new CutOptimizer();

            IProgressCallback callback = this;

            System.Threading.ThreadPool.QueueUserWorkItem(
                                      new System.Threading.WaitCallback(StartOpt),
                                      callback); 
        }


		/// <summary>
		/// 
		/// </summary>
		/// <param name="sender"></param>
		/// <param name="e"></param>
        private void Form1_SizeChanged(object sender, EventArgs e)
        {
            if (this.Width < 1000)
            {
                this.Width = 1000;
                return;
            }

            if (this.Height < 620)
            {
                this.Height = 620;
                return;
            }

            this.userPictureBox1.Size = new System.Drawing.Size(this.Width - 35, this.Height - 170);
            this.progressBar1.Width = this.Width - 380;
            this.tabControl1.Width = this.Width - 20;
            this.tabControl1.Height = this.Height - 140;
        }


        private void hScrollBar1_Scroll(object sender, ScrollEventArgs e)
        {
            PaintSolution();
        }


        private bool PaintSolution()
        {
            Object thisLock = new Object();
            lock (thisLock)
            {


                System.Drawing.Rectangle r;
                int prevx = 0;
                int binX = 10;
                int binY = 15;
                int curBin = 0;
                int aBin = 1;
                Bitmap offScreenBmp;
                System.Drawing.Graphics formGraphics;
                System.Drawing.SolidBrush myBrush;

                // napise ze je malo materialu
                if (dtO == null)
                {
                    offScreenBmp = new Bitmap(this.userPictureBox1.Width - 10, this.userPictureBox1.Height - 30);
                    formGraphics = System.Drawing.Graphics.FromImage(offScreenBmp);
                    myBrush = new System.Drawing.SolidBrush(System.Drawing.Color.Black);
                    r = new System.Drawing.Rectangle(0, 0, offScreenBmp.Width, offScreenBmp.Height);
                    formGraphics.FillRectangle(myBrush, r);
                    myBrush.Dispose();
                    myBrush = new System.Drawing.SolidBrush(System.Drawing.Color.Red);
                    formGraphics.DrawString("Málo materiálu !", new Font(FontFamily.GenericSerif, 27), myBrush, 10, 10);
                    formGraphics.Flush();
                    this.userPictureBox1.Image = (Image)offScreenBmp;
                    myBrush.Dispose();
                    formGraphics.Dispose();
                    Invalidate();
                    this.dGWv.DataSource = null;
                    this.dGWz.DataSource = null;
                    this.dGWp.DataSource = ds.Tables["Raws"];

                    return false;
                }

                double scale = (double)hSBsc.Value;

                if (scale >= 20)
                    scale -= 18;
                else
                    scale = 1 / (20 - scale);

                if (scale == 0) //??
                    scale = 1;

                int maxB = 0;

                // najde najdlhsi bin a porovna ho s velkostou okna
                foreach (DataRow dr in dtO.Rows)
                {
                    if (curBin != co.GetInt(dr["rawNo"]))
                    {
                        if (maxB < (int)(scale * co.GetInt(dr["rawLen"])))
                            maxB = (int)(scale * co.GetInt(dr["rawLen"]));

                        binX = binX + prevx + 8;// *co.GetInt(dr["rawNo"]);

                        curBin = co.GetInt(dr["rawNo"]);
                        prevx = (int)(scale * co.GetInt(dr["rawWid"]));
                    }
                }

                if ((double)maxB * (double)(binX + prevx) > 2000000.0)
                {
                    if (maxB > 3000)
                        maxB = 3000;
                    if (prevx > 3000)
                        prevx = 3000;
                    if (binX > 3000)
                        binX = 3000;
                    //scale--;
                }


                if (scale <= 0)
                    scale = 0.5;


                //this.Text = scale.ToString() + " " + hSBsc.Value.ToString();

                // vyrobi bitmapu podla najdlshieho binu alebo velkosti okna
                offScreenBmp = new Bitmap((binX + prevx) < this.userPictureBox1.Width - 10 ? this.userPictureBox1.Width - 10 : (binX + prevx) + 10,

                    maxB + 60 < this.userPictureBox1.Height - 30 ? this.userPictureBox1.Height - 30 : maxB + 60);

                prevx = 0;
                curBin = 0;
                binX = 10;

                formGraphics = System.Drawing.Graphics.FromImage(offScreenBmp);

                myBrush = new System.Drawing.SolidBrush(System.Drawing.Color.Black);

                r = new System.Drawing.Rectangle(0, 0, offScreenBmp.Width, offScreenBmp.Height);

                formGraphics.FillRectangle(myBrush, r);
                myBrush.Dispose();


                myBrush = new System.Drawing.SolidBrush(System.Drawing.Color.Red);


                // nakresli riesenie
                foreach (DataRow dr in dtO.Rows)
                {

                    if (curBin != co.GetInt(dr["rawNo"]))
                    {
                        binX = binX + prevx + 8;

                        // bin
                        curBin = co.GetInt(dr["rawNo"]);
                        prevx = (int)(scale * co.GetInt(dr["rawWid"]));
                        r = new System.Drawing.Rectangle(binX, binY, (int)(scale * co.GetDouble(dr["rawWid"])) /*+ 1*/, (int)(scale * co.GetDouble(dr["rawLen"])) /*+ 1*/);
                        myBrush = new System.Drawing.SolidBrush(System.Drawing.Color.Red);
                        formGraphics.FillRectangle(myBrush, r);
                        myBrush.Dispose();

                        // cislo binu
                        myBrush = new System.Drawing.SolidBrush(System.Drawing.Color.Blue);
                        formGraphics.DrawString(dr["rawNo"].ToString(), new Font(FontFamily.GenericSerif, 7), myBrush, binX, binY - 11);
                        myBrush.Dispose();

                        // poradie binu
                        myBrush = new System.Drawing.SolidBrush(System.Drawing.Color.Teal);
                        formGraphics.DrawString(aBin.ToString(), new Font(FontFamily.GenericSerif, 7), myBrush, binX + (int)(scale * co.GetInt(dr["rawWid"]) - 7), binY - 11);
                        myBrush.Dispose();
                        aBin++;


                        int rn = (int)dr["rawNo"];
                        DataRow drL = null;
                        if (ds.Tables["LeftOvers"] !=null)
                            drL = ds.Tables["LeftOvers"].Rows.Find(rn);

                        if (drL != null)
                        {
                            
                            // co zostalo a pojde na sklad
                            r = new System.Drawing.Rectangle(binX, binY + (int)(scale * co.GetDouble(drL["yBase"])), (int)(scale * co.GetDouble(drL["width"]) /*+ 1*/), 1 + (int)(scale * co.GetDouble(drL["length"])));
                            myBrush = new System.Drawing.SolidBrush(System.Drawing.Color.Green);
                            formGraphics.FillRectangle(myBrush, r);
                            myBrush.Dispose();
                        }
                    }

                    // item
                    myBrush = new System.Drawing.SolidBrush(Color.Orange);
                    Pen myPen = new System.Drawing.Pen(Color.Beige, 1);
                    myPen.DashPattern = new float[4] { 1, 3, 1, 2 };

                    r = new System.Drawing.Rectangle((int)(binX + scale * co.GetDouble(dr["xBase"]) /*+ 1*/), binY + (int)(scale * co.GetDouble(dr["yBase"]) /*+ 1*/), (int)(scale * co.GetDouble(dr["width"])) /*+ 1*/, (int)(scale * co.GetDouble(dr["length"])) /*+ 1*/);
                    formGraphics.FillRectangle(myBrush, r);
                    r.Width -= 1;
                    r.Height -= 1;
                    formGraphics.DrawRectangle(myPen, r);
                    myBrush.Dispose();
                    myPen.Dispose();

                    // cislo itemu
                    myBrush = new System.Drawing.SolidBrush(Color.White);
                    formGraphics.DrawString(dr["id"].ToString(), new Font(FontFamily.GenericSerif, 7), myBrush, binX + (int)(scale * co.GetDouble(dr["xBase"])), binY + (int)(scale * co.GetDouble(dr["yBase"])));
                    myBrush.Dispose();
                }


                myBrush = new System.Drawing.SolidBrush(Color.Aquamarine);

                if (waste > 10000000)
                    formGraphics.DrawString("odp " + Math.Round(waste / 1000000, 4).ToString() + " m2 ~ " + Math.Round(100 * waste / total, 4).ToString() + " % ~" + (aBin - 1) + " ks", new Font(FontFamily.GenericSerif, 20), myBrush, 20, offScreenBmp.Height - 30);
                else
                    if (waste > 10000)
                        formGraphics.DrawString("odp " + Math.Round(waste / 100, 4).ToString() + " cm2 ~ " + Math.Round(100 * waste / total, 4).ToString() + " % ~" + (aBin - 1) + " ks", new Font(FontFamily.GenericSerif, 20), myBrush, 20, offScreenBmp.Height - 30);
                    else
                        formGraphics.DrawString("odp " + Math.Round(waste, 4).ToString() + " mm2 ~ " + Math.Round(100 * waste / total, 4).ToString() + " % ~" + (aBin - 1) + " ks", new Font(FontFamily.GenericSerif, 20), myBrush, 20, offScreenBmp.Height - 30);

                myBrush.Dispose();

                formGraphics.Flush();


                this.userPictureBox1.Image = (Image)offScreenBmp;


                myBrush.Dispose();
                formGraphics.Dispose();

                Invalidate();

                return true;
            }
        }

        private void Rez_Shown(object sender, EventArgs e)
        {
            button1_Click(sender, e);
        }

        // cancel
        private void button2_Click(object sender, EventArgs e)
        {
            bOK = false;
            this.Close();
        }




        private void rTrace_CheckedChanged(object sender, EventArgs e)
        {
            if (rTrace.Checked)
            {
                progressBar1.Maximum = this.ds.Tables[0].Rows.Count + 1;
                what = 1;
            }
        }



        private void rTile_CheckedChanged(object sender, EventArgs e)
        {
            if (rTile.Checked)
            {
                progressBar1.Maximum = (int)this.nuIter.Value;
                what = 3;
            }
        }

        private void Rez_Shown_1(object sender, EventArgs e)
        {
            button1_Click(sender, e);
        }

        private void button3_Click_1(object sender, EventArgs e)
        {
            bStop = true;
            dtO = null;
            DoDone(null);
            Invalidate();
        }

    }
}



