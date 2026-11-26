using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using System.Data;

namespace SBO
{






    public class CutOptimizer
    {





        // backtrace

        class Item
        {
            public double height;
            public double width;
            public double yBase;
            public double xBase;
            public int nBin;
        }

        // toto treba rozsirit, ak maju mat bins roznu velkost
        class BinBrutal
        {
            public double hleft;
            
        }
        IProgressCallback callback;
        int nITmax;
        bool found = false;
        int nbin = 1;
        int nItem = 0;
        ArrayList items;
        ArrayList brutbins;
        double length = 0;
        double width = 0;
        double lowest = 0;
        double templowest = 100000000000.0;
        int iteracii = 0;
        double oddlzka, dodlzka;
        bool zakdlzka;

        bool PackBrutal(DataTable dt, DataTable dtBinSort, DataTable dtL)
        {

            // toto ak maju mat bins roznu velkost sa bude citat
            // v cykle dole : for (int bi = 1; bi <= dtBinSort.Rows.Count; bi++) 
            length = GetDouble(dtBinSort.Rows[0]["length"]) + cutWidth - trimB - trimU;
            width = GetDouble(dtBinSort.Rows[0]["width"]) + cutWidth - trimL - trimR;


            items = new ArrayList(dt.Rows.Count);
            brutbins = new ArrayList(dtBinSort.Rows.Count);

            foreach (DataRow dr in dt.Rows)
            {
                Item i = new Item();
                i.height = GetDouble(dr["length"]) + cutWidth;
                i.width = GetDouble(dr["width"]) + cutWidth;
                i.nBin = -1;
                items.Add(i);
            }


            foreach (DataRow dr in dt.Rows)
            {
                BinBrutal b = new BinBrutal();
                b.hleft = length;
                
                brutbins.Add(b);
            }
            foreach (DataRow dr in dt.Rows)
            {
                BinBrutal b = new BinBrutal();
                b.hleft = length;

                brutbins.Add(b);
            }

            for (int bi = 1; bi <= brutbins.Count; bi++)
            {
                found = false;
                iteracii = 0;
                if (!PackBin(bi, length, nItem))
                {

                    for (int aa = 0; aa < items.Count; aa++)
                        if (((Item)(items[aa])).nBin == bi)
                        {
                            ((Item)(items[aa])).yBase = 0;
                            ((Item)(items[aa])).xBase = 0;
                            ((Item)(items[aa])).nBin = -1;
                        }


                    // nepodarilo sa na nulu, tak packaj na minimum
                    if (templowest == 10000000000.0)
                        break;
                    lowest = templowest;

                    if (zakdlzka)
                        if (lowest < dodlzka && lowest > oddlzka)
                            lowest = templowest = dodlzka;


                    iteracii = 0;
                    PackBin(bi, length, nItem);
                    if (templowest < lowest)
                        lowest = templowest;
                    templowest = 10000000000.0;
                }
                if (templowest < lowest)
                    lowest = templowest;

                ((BinBrutal)(brutbins[bi - 1])).hleft = lowest;
            }

            // este kontrola, ci je vsetko zabalene - ci bolo dost materialu
            for (int i = 0; i < dt.Rows.Count; i++)
                if (((Item)(items[i])).nBin == -1)
                {

                            return false;
                    }
                        
               
            return true;
        }


        int PackRight(double widItem, double yBase, double height, int index, int bin)
        {
            int a = 0;
            double widleft = width - widItem;
            while (++index < items.Count)
            {
                if (((Item)(items[index])).nBin != -1)
                    continue;
                if (((Item)(items[index])).height > height)
                    continue;
                if (((Item)(items[index])).width > widleft)
                    continue;

                ((Item)(items[index])).nBin = bin;
                ((Item)(items[index])).yBase = yBase;

                ((Item)(items[index])).xBase = width - widleft;

                widleft -= ((Item)(items[index])).width;
                a++;
                if (widleft == 0)
                    break;
            }
            return a;
        }

        void UnPackRight(double yBase, int bin, int ind)
        {
            for (int a = 0; a < items.Count; a++)
            {

                if (((Item)(items[a])).yBase == yBase && ((Item)(items[a])).nBin == bin && a != ind && ((Item)(items[a])).xBase!=0)
                {

                    ((Item)(items[a])).nBin = -1;
                    ((Item)(items[a])).yBase = 0;
                    ((Item)(items[a])).xBase = 0;

                }


            }



        }


        bool PackBin(int nb, double len, int nit)
        {
            if (found) return true;

            if (iteracii > nITmax)
                return false;


            int a = 0;
            while (nit + a < items.Count && ((Item)(items[nit + a])).nBin != -1)
            {
                a++;
            }

            if (nit + a == items.Count)
                return false;

            while (len > lowest && nit + a < items.Count && !found)
            {

                if (   (    Math.Round(((Item)(items[nit + a])).height,6) <= Math.Round(len - lowest,6)

                    ||

                    (  Math.Round( ((Item)(items[nit + a])).height,6) > Math.Round(len - oddlzka,6) && Math.Round(((Item)(items[nit + a])).height,6) <= Math.Round(len,6)))
                    
                    && ((Item)(items[nit + a])).nBin == -1)
                {
                    ((Item)(items[nit + a])).yBase = length - len;
                    len -= ((Item)(items[nit + a])).height;
                    ((Item)(items[nit + a])).nBin = nb;

                    PackRight(((Item)(items[nit + a])).width, ((Item)(items[nit + a])).yBase, ((Item)(items[nit + a])).height, nit + a, nb);

                    if (len < templowest)
                    {
                        templowest = len;
                        iteracii = 0;
                    }

                    if (callback != null)
                    {

                        if (callback.Stop())
                        {
                            callback.Done(null);
                            return false;
                        }
                        callback.StepTo(nit + a);

                    }

                    if (len <= lowest)
                    {
                        found = true;
                        return true;
                    }

                    if (!PackBin(nb, len, nit + a + 1))
                    {
                        double curh = ((Item)(items[nit + a])).height;
                        ((Item)(items[nit + a])).nBin = -1;
                        UnPackRight(((Item)(items[nit + a])).yBase, nb, nit + a);
                        ((Item)(items[nit + a])).yBase = 0;
                        
                        len += curh;

                        

                        while (++nit + a < items.Count && (
                        ((Item)(items[nit + a])).height == curh || ((Item)(items[nit + a])).nBin !=-1    )) ;
                        //   nit++;
                        iteracii++;
                        if (iteracii > nITmax)
                            return false;
                    }
                }
                else
                {
                    nit++;
                }
            }

            //if (found) return true;
            //if (nit + a >= items.Count) return false;
            //if (nit >= items.Count) return true;
            //return true;

            if (found) return found;
            if (nit + a >= items.Count) return false;
            found = true;
            return found;

        }




        double CalcUsed(int n)
        {

            double size = 0;

            int aa = 0;

            while (aa < n)
            {

                size += (((Item)items[aa]).height - cutWidth) * (((Item)items[aa]).width - cutWidth);

                aa++;
            }

            return size;

        }









        // moj algoritmus na 2d a rozne velkosti vsetkeho.

        double CalcWaste(int[] b, double[][] w, int ub, int n, ref double tot)
        {

            double waste = 0;
            double total = 0;


            for (int a = 0; a < ub; a++)
            {
                total = (bins[a].width - cutWidth + trimL + trimR) * (bins[a].height - cutWidth + trimB + trimU);

                double reuse = (bins[a].hleft + trimB - cutWidth < cutOffBack ? 0 : (bins[a].width - cutWidth + trimL + trimR) * (bins[a].hleft + trimB - cutWidth));

                double used = CalcUsed(a, b, w, n);

                waste += total - reuse - used;
                tot += total;
            }
            return waste;
        }


        double CalcUsed(int a, int[] b, double[][] w, int n)
        {

            double size = 0;

            int aa = 0;

            while (aa < n)
            {
                if (b[aa] == a)
                    size += (w[0][aa] - cutWidth) * (w[1][aa] - cutWidth);

                aa++;
            }

            return size;

        }


        void InitBins(System.Data.DataTable dtR, System.Data.DataTable dtBinSort, int n, int[] ordbin, double cutWidth)
        {

            for (int a = 0; a < bins.Length; a++)
            {
                if (a < dtR.Rows.Count)
                {
                    System.Data.DataRow dr = dtBinSort.Rows[a];
                    ordbin[a] = Int32.Parse(dr["Id"].ToString()) - 1;
                    bins[a].hleft = bins[a].height = GetDouble(dr["Length"]) + cutWidth - trimB - trimU;
                    bins[a].nitem = 0;
                    bins[a].currx = 0;
                    bins[a].currh = 0;
                    bins[a].wleft = bins[a].width = GetDouble(dr["Width"]) + cutWidth - trimL - trimR;
                    bins[a].levItNo = new int[n + 1];
                    for (int ili = 0; ili <= n; ili++)
                        bins[a].levItNo[ili] = -1;
                }
                else
                {
                    // extra bins to make the algorithm happy
                    bins[a].hleft = bins[a].height = 0;
                    bins[a].nitem = 0;
                    bins[a].currx = bins[a].currh = 0;
                    bins[a].wleft = bins[a].width = 0;
                    bins[a].levItNo = new int[n + 1];
                    for (int ili = 0; ili <= n; ili++)
                        bins[a].levItNo[ili] = -1;
                    ordbin[a] = a;
                }
            }
            ordbin[n] = n;
        }

        public double GetDouble(object o)
        {

            string s = o.ToString();
            double d;

            if (double.TryParse(s.Replace(',', '.'), out d))
                return d;

            if (double.TryParse(s.Replace('.', ','), out d))
                return d;

            return 0;
        }

        /* SECTION a): core procedures */

        /* hybrid heuristic for 2D bin packing with guilotine cuts */
        int HnextFit(
            int n, double[][] w, double[][] x, int[] b, double kk
            )
        {
            int i, j, ub;
            double[][] pw; double[][] px; int[] pb; int[] ord;

            Hashtable ooo = new Hashtable();
            int idBin = 0;
            ub = 0;

            pw = new double[2][];
            px = new double[2][];
            for (i = 0; i < 2; i++)
            {
                pw[i] = new double[n];
                px[i] = new double[n];
            }

            pb = new int[n];

            for (i = 0; i < n; i++) pb[i] = -1;

            ord = new int[n];



            sortDT(n, w[0], w[1], ord);

            for (i = 0; i < n; i++)
                for (j = 0; j < 2; j++)
                    pw[j][i] = w[j][ord[i]];


            /* hybrid guilotine cuts & pseudo next fit packing */
            // cez vsetky itemy
            for (i = 0; i < n; i++)
            {
                if (ooo.ContainsKey(i))
                    continue;

                while (FitSameLevel(i, idBin, pw))
                {
                    Pack(i, idBin, ref ub, pb, pw, px, true);
                    int ii = i + 1;
                    while (TryFind(ref ii, pw, idBin, n, i, kk))
                    {
                        if (!ooo.ContainsKey(ii))
                        {
                            Pack(ii, idBin, ref ub, pb, pw, px, true);
                            ooo.Add(ii, null);

                        }
                        ii++;
                    }
                    goto nextitem;
                }

                idBin = 0;
                while (idBin < dtR.Rows.Count)
                {
                    while (FitSameLevel(i, idBin, pw))
                    {
                        Pack(i, idBin, ref ub, pb, pw, px, true);

                        int ii = i + 1;
                        while (TryFind(ref ii, pw, idBin, n, i, kk))
                        {
                            if (!ooo.ContainsKey(ii))
                            {
                                Pack(ii, idBin, ref ub, pb, pw, px, true);
                                ooo.Add(ii, null);

                            }
                            ii++;
                        }

                        goto nextitem;
                    }

                    // ak sa zmesti na next level
                    if (FitNextLevel(i, idBin, pw))
                    {
                        // tak zapakuj na next level
                        Pack(i, idBin, ref ub, pb, pw, px, false);

                        int ii = i + 1;
                        while (TryFind(ref ii, pw, idBin, n, i, kk))
                        {
                            if (!ooo.ContainsKey(ii))
                            {
                                Pack(ii, idBin, ref ub, pb, pw, px, true);
                                ooo.Add(ii, null);
                            }
                            ii++;
                        }
                        goto nextitem;
                    }
                    else
                    {
                        // ak sa nezmesti na tomto bine, tak chod na vyssi bin
                        idBin++;
                    }
                }

                if (idBin == dtR.Rows.Count)
                    return -1;

                idBin = 0;
            nextitem: ;
            }

            for (i = 0; i < n; i++)
            {
                for (j = 0; j < 2; j++) x[j][ord[i]] = px[j][i];
                b[ord[i]] = pb[i];
            }

            return (ub /*+ 1*/);
        }

        bool FitSameLevel(int iItem, int iBin, double[][] items)
        {
            if (bins[iBin].wleft >= items[0][iItem] && bins[iBin].height -
                bins[iBin].currh >= items[1][iItem])
                return true;

            return false;
        }

        bool FitNextLevel(int iItem, int iBin, double[][] items)
        {
            if (bins[iBin].width >= items[0][iItem] && bins[iBin].hleft >= items[1][iItem])
                return true;
            return false;
        }

        bool TryFind(ref int ii, double[][] pw, int idBin, int n, int i, double kk)
        {
            if (bins[idBin].wleft <= 0)
            {
                ii = n;
                return false;
            }
            while (ii < n)
            {
                if (pw[0][ii] <= bins[idBin].width - bins[idBin].currx && pw[1][ii] <=
                    pw[1][i] && pw[1][ii] > pw[1][i] / kk)
                    return true;
                ii++;
            }
            return false;
        }

        void Pack(int iItem, int iBin, ref int ub, int[] pb, double[][] items, double[][] coords, bool curlevel)
        {

            // nezacinaj novy level a packaj na max.current, hociktorej urovne 
            if (curlevel && bins[iBin].nitem > 0)
            {
                double curTempX = 0;
                int i = bins[iBin].nitem;
                while (bins[iBin].levItNo[i] == -1 && i > 0)
                {
                    i--;
                }
                int aa = i;

                bool inside = false;
                while (i >= 0 && items[1][bins[iBin].levItNo[i]] < items[1][iItem])
                {
                    curTempX += items[0][bins[iBin].levItNo[i]];
                    i--;
                    inside = true;
                }
                if (inside)
                {
                    i++;
                    if (i >= 0)
                    {
                        coords[0][iItem] = bins[iBin].currx - curTempX;
                        for (int a = aa; a >= i; a--)
                        {
                            double coo = coords[0][bins[iBin].levItNo[a]];
                            bins[iBin].levItNo[a + 1] = bins[iBin].levItNo[a];

                            coords[0][bins[iBin].levItNo[a + 1]] = coo + items[0][iItem];
                        }
                    }
                }
                else
                {
                    i++;
                    coords[0][iItem] = bins[iBin].currx;
                }
                bins[iBin].levItNo[i] = iItem;
                bins[iBin].currx += items[0][iItem];
                // nemen currh, len prirad currh do ysuradnic itemu
                coords[1][iItem] = bins[iBin].currh;
                // zmensi wleft
                bins[iBin].wleft -= items[0][iItem];
                // ak hleft current > hleft po prebublani tohto itemu tak ju zmen
                double hltemp = bins[iBin].height - (bins[iBin].currh + items[1][iItem]);
                if (bins[iBin].hleft > hltemp)
                    bins[iBin].hleft = hltemp;
            }
            // zacni next level
            else
            {
                bins[iBin].levItNo[0] = iItem;
                for (int a = 1; a < bins[iBin].nitem + 1; a++)
                {
                    bins[iBin].levItNo[a] = -1;
                }
                coords[0][iItem] = 0;
                bins[iBin].currh = bins[iBin].height - bins[iBin].hleft;
                bins[iBin].hleft -= items[1][iItem];
                coords[1][iItem] = bins[iBin].currh;
                bins[iBin].currx = items[0][iItem];
                bins[iBin].wleft = bins[iBin].width - bins[iBin].currx;
            }

            pb[iItem] = iBin;
            if (bins[iBin].nitem++ == 0)
                ub++;
        }


        /* SECTION e): general utility procedures */

        void sortDT(int n, double[] wx, double[] wy, int[] o)
        {
            System.Data.DataTable dt = new System.Data.DataTable();


            dt.Columns.Add("n", typeof(int));
            dt.Columns.Add("wx", typeof(double));
            dt.Columns.Add("wy", typeof(double));
            dt.Columns.Add("o", typeof(int));
            dt.BeginLoadData();
            for (int k = 0; k < n; k++)
                dt.Rows.Add(new object[] { k, wx[k], wy[k], 0 });
            dt.EndLoadData();



            System.Data.DataRow[] drr = dt.Select("", "wx DESC, wy DESC");


            for (int k = 0; k < n; k++)
                o[k] = (Int32.Parse(drr[k].ItemArray[0].ToString()));
        }

        void sort(
            int n, double[] v, int[] o
             )
        {
            int[] t; int h; int k;

            t = new int[n];

            for (k = 0; k < n; k++) t[k] = o[k] = 0;
            for (k = 0; k < n; k++)
            {
                for (h = k + 1; h < n; h++)
                {
                    if (v[h] > v[k]) t[k]++;
                    else t[h]++;
                }
                o[t[k]] = k;
            }

        }

        public int GetInt(object o)
        {
            string s = o.ToString().Replace(',', '.');

            int b;
            if (s.Contains("."))
                b = s.IndexOf('.');
            else
                b = s.Length;

            s = s.Substring(0, b);

            return Int32.Parse(s);
        }







        struct Bin
        {
            public double width;
            public double height;
            public double wleft;
            public double hleft;
            public int nitem;
            public double currx;
            public double currh;
            public int[] levItNo;
        }

        //public Hashtable hitems = new Hashtable();

        // bins su usporiadane podla velkosti:  height ASC, widht ASC !!!!!!!!!!!!!!!!!!!!!!!!!
        Bin[] bins;
        double trimL, trimR, trimU, trimB, cutWidth, cutOffBack;
        private System.Data.DataTable dtR;

        public System.Data.DataTable optimize(System.Data.DataSet ds, double cutWidth,
            double trimL, double trimR, double trimU, double trimB,
            double cutOffBack, int strength, out double was, out double total, object o, int que, bool zakdlzka, double oddlzka, double dodlzka)
        {
            int i, ub;
            int n;

            this.zakdlzka = zakdlzka;
            this.oddlzka = Math.Round(oddlzka, 6);
            this.dodlzka = Math.Round(dodlzka, 6);

            this.cutWidth = cutWidth;
            this.trimB = trimB;
            this.trimR = trimR;
            this.trimU = trimU;
            this.trimL = trimL;
            this.cutOffBack = cutOffBack;

            nITmax = strength;

            was = 100000000;

            double[][] w; double[][] x;
            int[] b;

            if (ds.Tables.Contains("ItemsSolution"))
                ds.Tables.Remove("ItemsSolution");


            if (ds.Tables.Contains("LeftOvers"))
                ds.Tables.Remove("LeftOvers");



            // priprava datovych struktur a uprava vstupnych tabuliek
            System.Data.DataTable dt = ds.Tables[0];
            System.Data.DataTable dtR1 = ds.Tables[1];
            bins = new Bin[dt.Rows.Count];
            n = dt.Rows.Count;
            int[] ordbin = new int[n + 1];
            dtR = dtR1.Clone();
            dtR.Columns["Length"].DataType = typeof(Double);
            dtR.Columns["Width"].DataType = typeof(Double);
            System.Data.DataRow[] drbR = dtR1.Select("", "");
            dtR.BeginLoadData();
            for (int ind = 0; ind < drbR.Length; ind++)
                dtR.Rows.Add(drbR[ind].ItemArray);
            dtR.EndLoadData();
            System.Data.DataTable dtBinSort = dtR.Clone();
            System.Data.DataRow[] drb = dtR.Select("", "Length ASC, width DESC");
            dtBinSort.BeginLoadData();
            for (int ind = 0; ind < drb.Length; ind++)
                dtBinSort.Rows.Add(drb[ind].ItemArray);
            dtBinSort.EndLoadData();

            System.Data.DataTable dtL = dtR1.Clone();
            dtL.TableName = "LeftOvers";
            dtL.Columns["Id"].DataType = typeof(int);
            dtL.Columns.Add("fromId", typeof(int));
            dtL.Columns.Add("yBase", typeof(double));

            dtL.PrimaryKey = new System.Data.DataColumn[] { dtL.Columns["fromId"] };


            /* memory allocation */
            b = new int[n];// (double*)Memory.Alloc(n, sizeof(double));

            w = new double[2][];
            x = new double[2][];
            for (i = 0; i < 2; i++)
            {
                w[i] = new double[n];
                x[i] = new double[n];
            }


            if (o != null)
                callback = o as IProgressCallback;


            // priprava struktury vystupnych dat
            System.Data.DataTable dtO = dt.Clone();

            dtO.Columns.Add("rawNo", typeof(int));
            dtO.Columns.Add("rawLen", typeof(double));
            dtO.Columns.Add("rawWid", typeof(double));
            dtO.Columns.Add("yBase", typeof(double));
            dtO.Columns.Add("xBase", typeof(double));





            //dtO.Columns.Add("hLeft", typeof(double));
            total = 0;
            dt.PrimaryKey = new System.Data.DataColumn[] { dt.Columns["Id"] };


            int ii = 0;
            foreach (System.Data.DataRow dr in dt.Rows)
            {
                w[0][ii] = GetDouble(dr["Width"]) + cutWidth;
                w[1][ii] = GetDouble(dr["Length"]) + cutWidth;
                ii++;
            }

            int min = -1;
            int minub = n;
            double minwaste = 1000000000.0;



            // moj algoritmus
            switch (que)
            {
                case 3:
                    {
                        // vyroba hodot hladacieho pola podla poctu iteracii
                        double[] ff = new double[strength];
                        int idx = 1;
                        ff[0] = 1.0001;
                        while (idx < strength)
                        {
                            ff[idx++] = (double)(1.0001 +
                                (8.0 * (double)idx / (double)strength) * (double)
                                    ((double)idx / (double)strength));
                        }

                        double[] mw = new double[strength + 1];

                        // hladanie riesenia
                        for (int outer = 0; outer < strength; outer++)
                        {

                            if (callback != null)
                            {
                                if (callback.Stop())
                                {
                                    callback.Done(null);
                                    return null;
                                }
                                callback.StepTo(outer);

                            }

                            /* compute the solution */
                            InitBins(dtR, dtBinSort, n, ordbin, cutWidth);
                            ub = HnextFit(n, w, x, b, ff[outer]);

                            if (ub <= 0)
                            {
                                continue;
                            }

                            total = 0;

                            if (ub < minub)
                            {
                                min = outer;
                                minub = ub;
                                mw[outer] = minwaste = CalcWaste(b, w, ub, n, ref total);

                            }

                            if (ub == minub)
                            {
                                double waste = mw[outer] = CalcWaste(b, w, ub, n, ref  total);

                                if (waste < minwaste)
                                {
                                    min = outer;
                                    minub = ub;
                                    minwaste = waste;
                                }
                            }
                        }

                        if (min == -1)
                        {
                            if (callback != null)
                                callback.Done(null);

                            return null;
                        }

                        // najdene minimalne riesenie - vypocitaj ho
                        total = 0;
                        InitBins(dtR, dtBinSort, n, ordbin, cutWidth);
                        ub = HnextFit(n, w, x, b, ff[min]);
                        was = CalcWaste(b, w, ub, n, ref total);

                        object[] cols = new object[dt.Columns.Count + 5];

                        System.Collections.Hashtable aaa = new System.Collections.Hashtable();
                        int inde = 0;
                        dtO.BeginLoadData();
                        for (i = 1; i <= n; i++)
                        {
                            if (!aaa.ContainsKey(b[i - 1]))
                            {
                                // zvysilo viac nez cutoff limit, pridaj do zoznamu zvyskov vratenych na sklad
                                if (bins[b[i - 1]].hleft + trimB - cutWidth > cutOffBack)
                                {
                                    inde++;
                                    dtL.Rows.Add(new object[] { inde, Math.Round(bins[b[i - 1]].hleft + trimB - cutWidth, 6), Math.Round(bins[b[i - 1]].width - cutWidth + trimL + trimR, 6), ordbin[b[i - 1]] + 1, Math.Round(bins[b[i - 1]].height - bins[b[i - 1]].hleft + trimU, 6) });
                                }

                                aaa.Add(b[i - 1], null);
                            }

                            object[] oldRo = dt.Rows.Find(i).ItemArray;
                            int index;

                            for (index = 0; index < oldRo.Length; index++)
                                cols[index] = oldRo[index];

                            cols[index++] = ordbin[b[i - 1]] + 1;
                            cols[index++] = Math.Round(bins[b[i - 1]].height - cutWidth + trimU + trimB, 6);
                            cols[index++] = Math.Round(bins[b[i - 1]].width - cutWidth + trimL + trimR, 6);
                            cols[index++] = Math.Round(x[1][i - 1] + trimU, 6);
                            cols[index++] = Math.Round(x[0][i - 1] + trimL, 6);

                            dtO.Rows.Add(cols);




                        }
                        dtO.EndLoadData();
                    }

                    // tabu search - dobre na tyce :)
                    break;

                

                case 1:
                    {

                        if (!PackBrutal(dt, dtBinSort, dtL))
                        {
                            if (callback != null)
                                callback.Done(null);
                            return null;
                        }




                        object[] cols = new object[dt.Columns.Count + 5];

                        System.Collections.Hashtable aaa = new System.Collections.Hashtable();

                        dtO.BeginLoadData();
                        for (i = 1; i <= n; i++)
                        {

                            object[] oldRo = dt.Rows.Find(i).ItemArray;
                            int index;

                            for (index = 0; index < oldRo.Length; index++)
                                cols[index] = oldRo[index];

                            cols[index++] = ((Item)items[i - 1]).nBin;
                            cols[index++] = Math.Round(length - cutWidth + trimU + trimB, 6);
                            cols[index++] = Math.Round(width - cutWidth + trimL + trimR, 6);
                            cols[index++] = Math.Round(((Item)items[i - 1]).yBase + trimU, 6);
                            cols[index++] = Math.Round(((Item)items[i - 1]).xBase + trimL, 6);

                            dtO.Rows.Add(cols);



                        }
                        dtO.EndLoadData();


                        // a este na sklad

                        aaa = new System.Collections.Hashtable();
                        int inde = 0;

                        for (i = 1; i <= n; i++)
                        {

                            if (!aaa.ContainsKey(((Item)items[i - 1]).nBin))
                            {
                                // zvysilo viac nez cutoff limit, pridaj do zoznamu zvyskov vratenych na sklad
                                if (((BinBrutal)brutbins[((Item)items[i - 1]).nBin - 1]).hleft - cutWidth + trimU + trimB > cutOffBack)
                                {
                                    inde++;
                                    dtL.Rows.Add(new object[] { inde, Math.Round(((BinBrutal)brutbins[((Item)items[i-1]).nBin-1]).hleft + trimU + trimB, 6), 
                                        Math.Round(width - cutWidth + trimL + trimR, 6), 
                                        ((Item)items[i-1]).nBin, 
                                        Math.Round(length  - ((BinBrutal)brutbins[((Item)items[i-1]).nBin-1]).hleft , 6)});
                                }

                                aaa.Add(((Item)items[i - 1]).nBin, null);
                            }
                        }


                        // uf, teraz ratat odpad ...

                        total = aaa.Keys.Count * (length - cutWidth + trimU + trimB) * (width - cutWidth + trimL + trimR);






                        was = total - CalcUsed(n);



                        double reused = 0;
                        foreach (System.Data.DataRow dr in dtL.Rows)
                            reused += GetDouble(dr["width"]) * GetDouble(dr["length"]);

                        reused = Math.Round(reused, 6);
                        was -= reused;

                        break;
                    }
            }
            // usortuj vyrobky podla cisla polotovaru
            System.Data.DataTable dtOpSort = dtO.Clone();
            dtOpSort.Columns["Id"].DataType = typeof(int);
            System.Data.DataRow[] drr = dtO.Select("", "rawNo ASC, yBase ASC, xBase ASC");
            dtOpSort.BeginLoadData();
            for (int ind = 0; ind < drr.Length; ind++)
                dtOpSort.Rows.Add(drr[ind].ItemArray);
            dtOpSort.EndLoadData();


            dtOpSort.TableName = "ItemsSolution";
            ds.Tables.Add(dtOpSort);
            ds.Tables.Add(dtL);

            if (callback != null)
                callback.Done(dtOpSort);

            return dtOpSort;
        }


    }




}