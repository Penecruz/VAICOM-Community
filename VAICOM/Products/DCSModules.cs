using System;
using System.Collections.Generic;
using VAICOM.Client;

namespace VAICOM
{
    namespace Products
    {

        public class DCSmodule
        {
            public string Id;
            public string Name;
            public string Alias;
            public string SpeechAlias;
            public int radiodelay;
            public int chnoffset;
            public bool IsFC;
            public bool ApxWpn;
            public bool ApxDir;
            public bool IsHelo;
            public bool Singlehotkey;
            public bool UseSingleRadioSelection;
            public bool Havedial;
            public bool IsMetric;
            public string Theme;
            public List<int> Flightmenu;

            public DCSmodule()
            {
                chnoffset = 1;
                radiodelay = 0;
            }
        }

        public static class DCSmodules
        {
            public static DCSmodule findmodulebyid(string id)
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    return null;
                }

                // F-14A variants share the same AIRIO-side/radio mapping implementation as F-14A/B.
                if (id.Equals("F-14A-95-GR", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("F-14A-135-GR-Early", StringComparison.OrdinalIgnoreCase)
                    || id.Equals("F-14A-135-GR", StringComparison.OrdinalIgnoreCase))
                {
                    DCSmodule f14ab;
                    if (LookupTable.TryGetValue("F-14B", out f14ab))
                    {
                        return f14ab;
                    }
                }

                DCSmodule result = null;

                foreach (KeyValuePair<string, DCSmodule> entry in LookupTable)
                {
                    if (id.IndexOf(entry.Value.Id, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        result = entry.Value;
                        break;
                    }
                }

                return result;
            }


            public static Dictionary<string, DCSmodule> LookupTable = new Dictionary<string, DCSmodule>(StringComparer.OrdinalIgnoreCase)
            {

                {"----",    new DCSmodule() { Id ="----", Name = "No Module",    Alias = "Detected", IsFC = false, ApxWpn = false,ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "Default",   SpeechAlias = "" } },

                // Alphabetical order (excluding Vaicom Community Additions and Community Mods)
                {"A-10A" ,  new DCSmodule() { Id ="A-10A",Name = "A-10A",   Alias = "Warthog", IsFC = true,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "RedFlag",   SpeechAlias = "A..Ten A"  } },
                {"A-10C" ,  new DCSmodule() { Id ="A-10C",Name = "A-10C",   Alias = "Warthog", IsFC = false, ApxWpn = true, ApxDir = true,   IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = false, Havedial = false, Theme = "Afghan",   SpeechAlias = "A..Ten Cee" } },
                {"A-10C_2", new DCSmodule() { Id ="A-10C_2",Name = "A-10C", Alias = "Warthog II", IsFC = false, ApxWpn = true, ApxDir = true,   IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = false, Havedial = false, Theme = "Afghan",   SpeechAlias = "A..Ten Cee two" } },
                {"AJS-37",  new DCSmodule() { Id ="AJS37",Name = "AJS-37",  Alias = "Viggen", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "NATO",      SpeechAlias = "A J S Thirty Seven"  } },
                {"AH-64D",  new DCSmodule() { Id ="AH-64D",Name = "AH-64D",  Alias = "Apache", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  UseSingleRadioSelection = true, Havedial = true, Theme = "NATO",    SpeechAlias = "Apache"  } },
                {"AV-8B",   new DCSmodule() { Id ="AV8BNA",Name = "AV-8B(NA)", Alias = "Harrier II", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "Navy",      SpeechAlias = "Harrier"  } },
                {"Bf-109",  new DCSmodule() { Id ="Bf-109K-4",Name ="Bf-109K-4",Alias = "Kurfurst", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, Theme = "WWII",      SpeechAlias = "B F One Oh Nine" } },
                {"C-101",   new DCSmodule() { Id ="C-101",Name = "C-101",   Alias = "Aviojet", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true , Havedial = false, IsMetric = true, Theme = "NATO",      SpeechAlias = "C One Oh One" } },
                {"CA",      new DCSmodule() { Id ="artillery_commander",Name = "CA",      Alias = "Combined Arms", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = false, Theme = "RedFlag",   SpeechAlias = "CA"  } },
                {"CE-2",    new DCSmodule() { Id ="CE-2", Name = "Christen",  Alias = "Eagle II", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, Theme = "RedFlag",    SpeechAlias = "Christen Eagle"  } },
                {"F-14B" ,  new DCSmodule() { Id ="F-14B", Name = "F-14A/B",  Alias = "Tomcat", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "Navy",      SpeechAlias = "F Fourteen", radiodelay =500, chnoffset = 0  } },
                {"F-14BU" , new DCSmodule() { Id ="F-14BU", Name = "F-14B(U)",  Alias = "Tomcat", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "Navy",      SpeechAlias = "F Fourteen", radiodelay =500, chnoffset = 0  } },
                {"F-15C" ,  new DCSmodule() { Id ="F-15C",Name = "F-15C",   Alias = "Eagle", IsFC = true,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "RedFlag",   SpeechAlias = "F..Fifteen C"  } },
                {"F-16C_50",new DCSmodule() { Id ="F-16C_50",Name = "F-16C",  Alias = "Viper", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",    SpeechAlias = "Viper"  } },
                {"F-5E-3",  new DCSmodule() { Id ="F-5E-3",Name = "F-5E",    Alias = "Tiger II", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = false, Theme = "Fallon",   SpeechAlias = "F Five E"  } }, // Includes F-5E Remastered
                {"F-5E-3_FC", new DCSmodule() { Id ="F-5E-3_FC",Name = "F-5E", Alias = "FC", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = false, Theme = "Fallon",   SpeechAlias = "F Five FC"  } }, //Add Flaming Cliffs version
                {"F-86F",   new DCSmodule() { Id ="F-86F Sabre",Name = "F-86F",   Alias = "Sabre", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true , Havedial = false, Theme = "RedFlag",   SpeechAlias = "F..Eighty Six"} },
                {"FA-18C" , new DCSmodule() { Id ="FA-18C_hornet",Name = "F/A-18C",  Alias = "Hornet", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "Navy",      SpeechAlias = "F A Eighteen C", radiodelay =0  } },
                {"Fw-190",  new DCSmodule() { Id ="FW-190D9",Name = "FW-190D9",Alias = "Dora", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, Theme = "WWII",      SpeechAlias = "Focke Wulf One Ninety" } },
                {"Fw-190A8",new DCSmodule() { Id ="FW-190A8",Name = "FW-190A8", Alias = "Anton", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, Theme = "WWII",      SpeechAlias = "Focke Wulf One Ninety Anton" } },
                {"Hawk",    new DCSmodule() { Id ="Hawk",Name = "T.1A",    Alias = "Hawk", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, Theme = "NATO",      SpeechAlias = "Hawk"  } },
                {"I-16",    new DCSmodule() { Id ="I-16", Name = "I-16",  Alias = "", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Eye Sixteen"  } },
                {"J-11A" ,  new DCSmodule() { Id ="J-11A",Name = "J-11A",   Alias = "Shenyang", IsFC = true,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Jay Eleven"} },
                {"JF-17",   new DCSmodule() { Id ="JF-17",Name = "JF-17",  Alias = "Thunder", IsFC = false, ApxWpn = true, ApxDir = true,   IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "Russia",      SpeechAlias = "J F Seventeen" } },
                {"KA-50",   new DCSmodule() { Id ="Ka-50",Name = "KA-50",   Alias = "BlackShark 3", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true,  Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true , Havedial = true, IsMetric = true,  Theme = "Russia",    SpeechAlias = "Black Shark" } },
                {"L-39C",   new DCSmodule() { Id ="L-39C",Name = "L-39C",   Alias = "Albatros", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = false, IsMetric = true, Theme = "NATO",      SpeechAlias = "Albatros"   } },
                {"L-39ZA",  new DCSmodule() { Id ="L-39ZA",Name = "L-39ZA",  Alias = "Albatros", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = false, IsMetric = true, Theme = "NATO",      SpeechAlias = "Albatros"   } },
                {"M-2000C", new DCSmodule() { Id ="M-2000C",Name = "Mirage", Alias = "2000C", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "RedFlag",   SpeechAlias = "Mirage Two Thousand C"} },
                {"Mi-24P",  new DCSmodule() { Id ="Mi-24P",Name = "Mi-24P",  Alias = "Hind", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true, Flightmenu = DcsClient.iCommandsequences.showflight2, Singlehotkey = true, UseSingleRadioSelection = true, Havedial = true, IsMetric = true, Theme = "Russia",    SpeechAlias = "Hind"  } },
                {"Mi-8MT",  new DCSmodule() { Id ="Mi-8MT",Name = "Mi-8MT",  Alias = "Magificent8", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true,  Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false , Havedial = true, IsMetric = true,  Theme = "Russia",    SpeechAlias = "M..Eye Eight" } },
                {"MiG-15Bis",new DCSmodule(){ Id ="MiG-15Bis",Name ="MiG-15Bis",Alias = "Fagot", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Mig..Fifteen" } },
                {"MiG-19P", new DCSmodule() { Id ="MiG-19P", Name = "MiG-19P",  Alias = "Farmer", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Mig..Nineteen"  } },
                {"MiG-21Bis",new DCSmodule(){ Id ="MiG-21Bis",Name ="MiG-21Bis",Alias = "Fishbed", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Mig Twenty One" } },
                {"MiG-29 Fulcrum" , new DCSmodule() { Id ="MiG-29 Fulcrum",Name = "MiG-29",  Alias = "Fulcrum", IsFC = false,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Fulcrum"} },
                {"MiG-29" , new DCSmodule() { Id ="MiG-29",Name = "MiG-29",  Alias = "FC", IsFC = true,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Mig Twenty Nine"} },
                {"Mosquito",new DCSmodule() { Id ="MosquitoFBMkVI",Name = "Mosquito",  Alias = "", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = false,  Havedial = false, Theme = "WWII",    SpeechAlias = "Mosquito"  } },
                {"P-47D",   new DCSmodule() { Id ="P-47D",Name = "P-47D", Alias = "Thunderbolt", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, Theme = "WWII",      SpeechAlias = "Pee Forty Seven" } },
                {"P-51D",   new DCSmodule() { Id ="P-51D",Name = "P-51D",   Alias = "Mustang", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true , Havedial = false, Theme = "WWII",      SpeechAlias = "Pee Fifty One" } },
                {"SA342L",  new DCSmodule() { Id ="SA342L",Name = "SA342L",  Alias = "Gazelle", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true,  Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = true, IsMetric = true,  Theme = "RedFlag",   SpeechAlias = "Gazelle"   } },
                {"SA342M",  new DCSmodule() { Id ="SA342M",Name = "SA342M",  Alias = "Gazelle", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true,  Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = true, IsMetric = true,  Theme = "RedFlag",   SpeechAlias = "Gazelle"  } },
                {"Spitfire",new DCSmodule() { Id ="SpitfireLFMkIX",Name = "Spitfire",Alias = "LFMkIX", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true , Havedial = false, Theme = "WWII",      SpeechAlias = "Spitfire" } },
                {"SU-25",   new DCSmodule() { Id ="Su-25",Name = "SU-25",   Alias = "Frogfoot", IsFC = true,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Sue..Twenty Five"} },
                {"SU-25T",  new DCSmodule() { Id ="Su-25T",Name = "SU-25T",  Alias = "Frogfoot", IsFC = true,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Sue..Twenty Five Tee"} },
                {"Su-27",   new DCSmodule() { Id ="Su-27",Name = "Su-27",   Alias = "Flanker", IsFC = true,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Sue..Twenty Seven" } },
                {"Su-33",   new DCSmodule() { Id ="Su-33",Name = "Su-33",   Alias = "Flanker-D", IsFC = true,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Sue Thirty Three"  } },
                {"TF-51D",  new DCSmodule() { Id ="TF-51D",Name = "TF-51D",  Alias = "Mustang", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true , Havedial = false, Theme = "WWII",      SpeechAlias = "Tee..F Fifty One"} },
                {"UH-1H",   new DCSmodule() { Id ="UH-1H",Name = "UH-1H",   Alias = "Huey", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true,  Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true , UseSingleRadioSelection = true, Havedial = true,  Theme = "RedFlag",   SpeechAlias = "Huey"} },
                {"Yak-52",  new DCSmodule() { Id ="Yak-52",Name = "Yak-52",  Alias = "", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = false, IsMetric = true, Theme = "Russia",    SpeechAlias = "Yak Fifty Two"  } },


                // Vaicom Community Additions
                {"MB-339A",   new DCSmodule() { Id ="MB-339A",Name = "MB-339A", Alias = "", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true,  Havedial = false, IsMetric = true, Theme = "NATO", SpeechAlias = "M..Bee Three Three Nine"  } },
                {"Mirage-F1", new DCSmodule() { Id ="Mirage-F1",Name = "Mirage-", Alias = "F1", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, IsMetric = true, Theme = "NATO", SpeechAlias = "F One"  } },
                {"F-15ESE",   new DCSmodule() { Id ="F-15ESE",Name = "F-15E", Alias = "Strike Eagle", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",   SpeechAlias = "F Fifteen E"  } },
                {"KA-50-3",   new DCSmodule() { Id ="Ka-50_3",Name = "KA-50",   Alias = "BlackShark", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true,  Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true , Havedial = true, IsMetric = true,  Theme = "Russia",    SpeechAlias = "Black Shark Three" } },
                {"F-4E-45MC", new DCSmodule() { Id ="F-4E-45MC",Name = "F-4E", Alias = "Phantom II", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",   SpeechAlias = "F Four E"  } },
                {"OH58D",     new DCSmodule() { Id ="OH58D",Name = "OH-58D", Alias = "Kiowa Warrior", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",   SpeechAlias = "Kiowa Warrior"  } },
                {"CH-47F",    new DCSmodule() { Id ="CH-47Fbl1",Name = "CH-47F", Alias = "Chinook", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true, UseSingleRadioSelection = true, Havedial = false, Theme = "Afghan",   SpeechAlias = "Chinook"  } },
                {"F4U-1D",    new DCSmodule() { Id ="F4U-1D",Name = "F4U-1D",Alias = "Corsair",  IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true , Havedial = true, Theme = "WWII",      SpeechAlias = "Corsair" } },                
                {"C-130J-30", new DCSmodule() { Id ="C-130J-30",Name = "C-130J-30", Alias = "Hercules", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true, UseSingleRadioSelection = true, Havedial = false, Theme = "NATO",   SpeechAlias = "Hercules"  } },
                {"F-100D",    new DCSmodule() { Id ="F-100D",Name = "F-100D", Alias = "Super Sabre", IsFC = false, ApxWpn = true, ApxDir = true,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = true, UseSingleRadioSelection = true, Havedial = false, Theme = "NATO",   SpeechAlias = "Super Sabre"  } },
                {"F-104",     new DCSmodule() { Id ="F-104",Name = "F-104", Alias = "Starfighter", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, UseSingleRadioSelection = true, Havedial = false, Theme = "NATO",   SpeechAlias = "F One Oh Four"  } },
                // Community Mods
                // Community Mods
                {"A-4E-C",      new DCSmodule() { Id ="A-4E-C", Name = "A-4", Alias = "Skyhawk", IsFC = true, ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = false,  Havedial = false, Theme = "Fallon",      SpeechAlias = "Sky Hawk" } },
                {"F-22A",       new DCSmodule() { Id ="F-22A", Name = "F-22A", Alias = "Raptor", IsFC = false,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "NATO",    SpeechAlias = "F Twenty Two" } },
                {"UH-60L",      new DCSmodule() { Id ="UH-60L",Name = "UH-60L",  Alias = "Blackhawk", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = false,  Havedial = true, Theme = "NATO",    SpeechAlias = "Black Hawk"  } },
                {"OH-6A",       new DCSmodule() { Id ="OH-6A",Name = "OH-6A",  Alias = "Loach", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = false,  Havedial = true, Theme = "Afghan",    SpeechAlias = "Loach"  } },
                {"AH-6J",       new DCSmodule() { Id ="AH-6J",Name = "AH-6J",  Alias = "Little Bird", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = true, Theme = "Afghan",    SpeechAlias = "Little Bird"  } },
                {"MH-6J",       new DCSmodule() { Id ="MH-6J",Name = "MH-6J",  Alias = "Little Bird", IsFC = false, ApxWpn = true, ApxDir = false,  IsHelo = true, Flightmenu = DcsClient.iCommandsequences.showflight2 ,Singlehotkey = true,  Havedial = true, Theme = "Afghan",    SpeechAlias = "Little Bird"  } },
                {"Hercules",    new DCSmodule() { Id ="Hercules", Name = "C-130", Alias = "Hurcules", IsFC = false,  ApxWpn = true, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "NATO",    SpeechAlias = "See One Thirty" } },
                {"T-45",        new DCSmodule() { Id ="T-45", Name = "T-45", Alias = "Goshawk", IsFC = false,  ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "NATO",    SpeechAlias = "Tee Forty Five" } },
                {"A-29B",       new DCSmodule() { Id ="A-29B", Name = "A-29B", Alias = "Super Tucano", IsFC = true,  ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "NATO",    SpeechAlias = "A.. Twenty Nine" } }, // Not inflight comms in mod yet
                {"F-16I",       new DCSmodule() { Id ="F-16I", Name = "F-16I", Alias = "Sufa", IsFC = false,  ApxWpn = true, ApxDir = true,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false, Havedial = false, Theme = "NATO",    SpeechAlias = "F Sixteen eye" } },
                {"F-16D_50",    new DCSmodule() { Id ="F-16D_50",Name = "F-16D",  Alias = "BLK50 Viper", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",    SpeechAlias = "Viper"  } },// IDF Mod Start
                {"F-16D_50_NS", new DCSmodule() { Id ="F-16D_50_NS",Name = "F-16D",  Alias = "BLK50 Viper", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",    SpeechAlias = "Viper"  } },//
                {"F-16D_52_NS", new DCSmodule() { Id ="F-16D_52_NS",Name = "F-16D",  Alias = "BLK52 Viper", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",    SpeechAlias = "Viper"  } },//
                {"F-16D_52",    new DCSmodule() { Id ="F-16D_52",Name = "F-16D",  Alias = "BLK52 Viper", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",    SpeechAlias = "Viper"  } },//
                {"F-16D_Barak_40",new DCSmodule() { Id ="F-16D_Barak_40",Name = "F-16D",  Alias = "Barak 40", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",    SpeechAlias = "Barak"  } },//
                {"F-16D_Barak_30",new DCSmodule() { Id ="F-16D_Barak_30",Name = "F-16D",  Alias = "Barak 30", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "NATO",    SpeechAlias = "Barak"  } },// IDF Mod End
                {"FA-18E",      new DCSmodule() { Id ="FA-18E",Name = "FA-18E",  Alias = "Super Hornet", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "Fallon",    SpeechAlias = "Super Hornet"  } },// SH Mod Start
                {"FA-18F",      new DCSmodule() { Id ="FA-18F",Name = "FA-18F",  Alias = "Super Hornet", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "Fallon",    SpeechAlias = "Super Hornet"  } },//
                {"EA-18G",      new DCSmodule() { Id ="EA-18G",Name = "EA-18G",  Alias = "Growler", IsFC = false, ApxWpn = false, ApxDir = false,  IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1 ,Singlehotkey = false,  Havedial = false, Theme = "Afghan",    SpeechAlias = "Growler"  } },// SH Mod End
                {"F-8E-Crusader", new DCSmodule() { Id ="F-8E-Crusader", Name = "F-8E", Alias = "Crusader", IsFC = false, ApxWpn = true, ApxDir = false, IsHelo = false, Flightmenu = DcsClient.iCommandsequences.showflight1, Singlehotkey = true, UseSingleRadioSelection = true, Havedial = false, Theme = "Navy", SpeechAlias = "Crusader" } },
            };
        }
    }
}