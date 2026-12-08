using System;
using System.Collections.Generic;

class Zakaznik
{
    public string Meno;
    public string Mesto;
}

class Balik
{
    public string Kod;
    public int HmotnostKg;
    public bool Doruceny;
    public Zakaznik Prijemca;

    public void VypisInfo()
    {
        string stav = "nedoručený";
        if (Doruceny)
        {
            stav = "doručený";
        }
        Console.WriteLine(Kod + ", " + HmotnostKg + " kg, " + stav + ", " + Prijemca.Meno + ", " + Prijemca.Mesto);
    }
}

class Dodavka
{
    public List<Balik> Baliky = new List<Balik>();

    public void PridajBalik(Balik balik)
    {
        Baliky.Add(balik);
    }

    public void VypisVsetky()
    {
        for (int i = 0; i < Baliky.Count; i++)
        {
            Balik balik = Baliky[i];
            balik.VypisInfo();
        }
    }

    public void VypisNedorucene()
    {
        for (int i = 0; i < Baliky.Count; i++)
        {
            Balik balik = Baliky[i];
            if (!balik.Doruceny)
            {
                balik.VypisInfo();
            }
        }
    }

    public int ZostavajucaHmotnost()
    {
        int sucet = 0;
        for (int i = 0; i < Baliky.Count; i++)
        {
            Balik balik = Baliky[i];
            if (!balik.Doruceny)
            {
                sucet = sucet + balik.HmotnostKg;
            }
        }
        return sucet;
    }

    public void Dorucit(string kod)
    {
        for (int i = 0; i < Baliky.Count; i++)
        {
            Balik balik = Baliky[i];
            if (balik.Kod == kod)
            {
                if (balik.Doruceny)
                {
                    Console.WriteLine("Balík " + kod + " už bol doručený.");
                }
                else
                {
                    balik.Doruceny = true;
                    Console.WriteLine("Balík " + kod + " je doručený.");
                }
                return;
            }
        }
        Console.WriteLine("Balík " + kod + " sa v dodávke nenachádza.");
    }

    public void VypisDoMesta(string mesto)
    {
        bool nasiel = false;
        for (int i = 0; i < Baliky.Count; i++)
        {
            Balik balik = Baliky[i];
            if (!balik.Doruceny && balik.Prijemca.Mesto == mesto)
            {
                balik.VypisInfo();
                nasiel = true;
            }
        }
        if (!nasiel)
        {
            Console.WriteLine("Do mesta " + mesto + " nevezieme žiadny balík.");
        }
    }

    public void VypisNajtazsi()
    {
        Balik najtazsi = null;
        for (int i = 0; i < Baliky.Count; i++)
        {
            Balik balik = Baliky[i];
            if (!balik.Doruceny)
            {
                if (najtazsi == null || balik.HmotnostKg > najtazsi.HmotnostKg)
                {
                    najtazsi = balik;
                }
            }
        }
        if (najtazsi == null)
        {
            Console.WriteLine("Všetky balíky sú doručené.");
        }
        else
        {
            najtazsi.VypisInfo();
        }
    }
}

class Program
{
    static void Main(string[] args)
    {
        // Nastaví kódovanie výstupu na UTF-8. Bez neho konzola nevypíše správne
        // slovenské znaky ako á, č, š, ž, ť, ý.
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        Dodavka dodavka = new Dodavka();

        Zakaznik jan = new Zakaznik();
        jan.Meno = "Ján Kováč";
        jan.Mesto = "Nitra";

        Zakaznik eva = new Zakaznik();
        eva.Meno = "Eva Malá";
        eva.Mesto = "Trnava";

        Zakaznik igor = new Zakaznik();
        igor.Meno = "Igor Tóth";
        igor.Mesto = "Nitra";

        Balik p1 = new Balik();
        p1.Kod = "P1";
        p1.HmotnostKg = 4;
        p1.Doruceny = true;
        p1.Prijemca = jan;
        dodavka.PridajBalik(p1);

        Balik p2 = new Balik();
        p2.Kod = "P2";
        p2.HmotnostKg = 12;
        p2.Doruceny = false;
        p2.Prijemca = eva;
        dodavka.PridajBalik(p2);

        Balik p3 = new Balik();
        p3.Kod = "P3";
        p3.HmotnostKg = 7;
        p3.Doruceny = false;
        p3.Prijemca = igor;
        dodavka.PridajBalik(p3);

        Console.WriteLine("Príkazy: All, Pending, Load, Deliver, City, Max, Exit");

        bool bezi = true;
        while (bezi)
        {
            Console.Write("Zadaj príkaz: ");
            string prikaz = Console.ReadLine();

            if (prikaz == "All")
            {
                dodavka.VypisVsetky();
            }
            else if (prikaz == "Pending")
            {
                dodavka.VypisNedorucene();
            }
            else if (prikaz == "Load")
            {
                int zostava = dodavka.ZostavajucaHmotnost();
                Console.WriteLine("V dodávke zostáva: " + zostava + " kg");
            }
            else if (prikaz == "Deliver")
            {
                Console.Write("Zadaj kód balíka: ");
                string kod = Console.ReadLine();
                dodavka.Dorucit(kod);
            }
            else if (prikaz == "City")
            {
                Console.Write("Zadaj mesto: ");
                string mesto = Console.ReadLine();
                dodavka.VypisDoMesta(mesto);
            }
            else if (prikaz == "Max")
            {
                dodavka.VypisNajtazsi();
            }
            else if (prikaz == "Exit")
            {
                Console.WriteLine("Koniec programu.");
                bezi = false;
            }
            else
            {
                Console.WriteLine("Neznámy príkaz.");
            }
        }
    }
}
