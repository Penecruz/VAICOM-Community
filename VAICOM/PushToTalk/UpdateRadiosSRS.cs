using System;
using System.Collections.Generic;
using System.Linq;
using VAICOM.Products;
using VAICOM.Servers;
using VAICOM.Static;

namespace VAICOM
{

    namespace PushToTalk
    {

        public partial class PTT
        {

            public class radioslotlist
            {
                public List<string> Slot_map = new List<string>();
            }

            public class radioslotdevicelist
            {
                public List<int> Slot_map_INT = new List<int>();
                public List<int> Slot_map_SRS = new List<int>();
                public List<int> Slot_map_CUS = new List<int>();
            }

            public static class maps
            {
                //not used for now, would really like to understand what the plan was here? -Pene
                public static Dictionary<string, radioslotdevicelist> slot_mapping_table = new Dictionary<string, radioslotdevicelist>()
                {
                    {"----" ,       new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },

                    {"A-10A" ,      new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-15C" ,      new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Su-25" ,      new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Su-25T" ,     new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-86F Sabre" ,new radioslotdevicelist() { Slot_map_INT = {0,26,0}, Slot_map_SRS = {26,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Ka-50" ,      new radioslotdevicelist() { Slot_map_INT = {48,49,0}, Slot_map_SRS = {48,49,0}, Slot_map_CUS = {0,0,0} } },
                    {"KA-50-3" ,    new radioslotdevicelist() { Slot_map_INT = {48,49,0}, Slot_map_SRS = {48,49,0}, Slot_map_CUS = {0,0,0} } },
                    {"Mi-8MT" ,     new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"UH-1H" ,      new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"A-10C" ,      new radioslotdevicelist() { Slot_map_INT = {55,54,56}, Slot_map_SRS = {55,54,56}, Slot_map_CUS = {0,0,0} } },
                    {"TF-51D" ,     new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"MiG-15Bis" ,  new radioslotdevicelist() { Slot_map_INT = {0,30,0}, Slot_map_SRS = {30,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Su-27" ,      new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Hawk" ,       new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"M-2000C" ,    new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },

                    {"artillery_commander", new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"FA-18C_hornet",       new radioslotdevicelist() { Slot_map_INT = {38,39,0}, Slot_map_SRS = {38,39,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-14" ,               new radioslotdevicelist() { Slot_map_INT = {3,4,0}, Slot_map_SRS = {3,4,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-14A" ,              new radioslotdevicelist() { Slot_map_INT = {4,4,0}, Slot_map_SRS = {3,4,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-14B" ,              new radioslotdevicelist() { Slot_map_INT = {3,4,0}, Slot_map_SRS = {3,4,0}, Slot_map_CUS = {0,0,0} } },
                    {"AJS37" ,              new radioslotdevicelist() { Slot_map_INT = {30,31,0}, Slot_map_SRS = {30,31,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-5E-3" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-5E-3_FC" ,          new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"P-51D" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"SpitfireLFMkIX",      new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"C-101" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Bf-109K-4" ,          new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"FW-190D9" ,           new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Su-33" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"MiG-21Bis" ,          new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"L-39ZA" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"L-39C" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"SA342M" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"SA342L" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"MiG-29" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"J-11A" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"AV8BNA" ,             new radioslotdevicelist() { Slot_map_INT = {2,3,0}, Slot_map_SRS = {2,3,0}, Slot_map_CUS = {2,3,0} } },
                    {"F-16C_50" ,           new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Yak-52" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Mi-24P" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"AH-64D" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"MiG-19P" ,            new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"JF-17" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"I-16" ,               new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Fw-190A8" ,           new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"P-47D" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"CE-2" ,               new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-104C" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-104G" ,             new radioslotdevicelist() { Slot_map_INT = {5,6,7}, Slot_map_SRS = {5,6,7}, Slot_map_CUS = {5,6,7} } },
                    {"F-104S" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"TF-104G" ,            new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-104" ,              new radioslotdevicelist() { Slot_map_INT = {5,6,7}, Slot_map_SRS = {5,6,7}, Slot_map_CUS = {5,6,7} } },

                    {"Mirage-F1" ,          new radioslotdevicelist() { Slot_map_INT = {6,7,0}, Slot_map_SRS = {6,7,0}, Slot_map_CUS = {0,0,0} } },
                    {"MB-339A" ,            new radioslotdevicelist() { Slot_map_INT = {6,7,0}, Slot_map_SRS = {6,7,0}, Slot_map_CUS = {0,0,0} } },
                    {"F15-ESE" ,            new radioslotdevicelist() { Slot_map_INT = {7,8,0}, Slot_map_SRS = {7,8,0}, Slot_map_CUS = {7,8,0} } },
                    {"A-29B" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"UH-60L" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"OH-6A" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"AH-6J" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"MH-6J" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"Hercules" ,           new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"T-45" ,               new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-4E-45MC" ,          new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"OH58D" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"CH-47Fbl1" ,          new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F4U-1D" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"MiG-29 Fulcrum" ,     new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"C-130J-30" ,          new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-100D" ,             new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-22A" ,              new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },
                    {"F-8E-Crusader" ,      new radioslotdevicelist() { Slot_map_INT = {0,0,0}, Slot_map_SRS = {0,0,0}, Slot_map_CUS = {0,0,0} } },

                };

                public static Dictionary<string, radioslotlist> mapping_Ref = new Dictionary<string, radioslotlist>() //Radio Display Names as listed in the module comms definitions
                {
                    {"----" , new radioslotlist() { Slot_map = {"VHF AM","UHF","VHF FM"} } },

                    {"A-10A" ,      new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"F-15C" ,      new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"Su-25" ,      new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"Su-25T" ,     new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"F-86F Sabre" ,new radioslotlist() { Slot_map = { "AN/ARC-27", "", "" } } },
                    {"Ka-50" ,      new radioslotlist() { Slot_map = { "R-800", "R-828", "" } } },
                    {"Mi-8MT" ,     new radioslotlist() { Slot_map = { "R-863", "JADRO-1A", "R-828" } } },
                    {"UH-1H" ,      new radioslotlist() { Slot_map = { "Interphone", "VHF FM", "CB UHF", "VHF AM"  } } },
                    {"A-10C" ,      new radioslotlist() { Slot_map = { "VHF AM (ARC-210)", "UHF AM (ARC-164)", "VHF FM (ARC-186)" } } },
                    {"TF-51D" ,     new radioslotlist() { Slot_map = { "SCR522A", "", "" } } },
                    {"MiG-15Bis" ,  new radioslotlist() { Slot_map = { "RSI-6K", "", "" } } },
                    {"Su-27" ,      new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"Hawk" ,       new radioslotlist() { Slot_map = { "VHF", "UHF", ""} } },
                    {"M-2000C" ,    new radioslotlist() { Slot_map = { "VHF", "UHF", ""} } },

                    {"artillery_commander",new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"FA-18C_hornet", new radioslotlist() { Slot_map = { "COMM1: ARC-210", "COMM2: ARC-210", ""} } },
                    {"F-14" ,       new radioslotlist() { Slot_map = { "UHF ARC-159", "VHF/UHF ARC-182", "" } } },
                    {"F-14B" ,      new radioslotlist() { Slot_map = { "UHF ARC-159", "VHF/UHF ARC-182", "" } } },
                    {"F-14BU" ,     new radioslotlist() { Slot_map = { "UHF ARC-159", "VHF/UHF ARC-182", "" } } },
                    {"AJS37" ,      new radioslotlist() { Slot_map = { "FR22", "FR24", "" } } },// HB Changed names to identify radios correctly :).
                    {"F-5E-3" ,     new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "", "" } } },
                    {"F-5E-3_FC" ,  new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } }, // Adds Flaming Cliffs version
                    {"P-51D" ,      new radioslotlist() { Slot_map = { "SCR522A", "", "" } } },
                    {"SpitfireLFMkIX",new radioslotlist() { Slot_map = { "SCR522A", "", "" } } },
                    {"C-101" ,      new radioslotlist() { Slot_map = { "CB UHF", "CB VHF", ""} } },
                    {"Bf-109K-4" ,  new radioslotlist() { Slot_map = { "FuG16ZY", "", "" } } },
                    {"FW-190D9" ,   new radioslotlist() { Slot_map = { "FuG165ZY", "", "" } } },
                    {"Su-33" ,      new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"MiG-21Bis" ,  new radioslotlist() { Slot_map = { "R-828", "", "" } } },
                    {"L-39ZA" ,     new radioslotlist() { Slot_map = { "R-832M", "", "" } } },
                    {"L-39C" ,      new radioslotlist() { Slot_map = { "R-832M", "", "" } } },
                    {"SA342M" ,     new radioslotlist() { Slot_map = { "VHF AM", "UHF AM", "VHF FM" } } },
                    {"SA342L" ,     new radioslotlist() { Slot_map = { "VHF AM", "UHF AM", "VHF FM" } } },
                    {"MiG-29" ,     new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"J-11A" ,      new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } },
                    {"AV8BNA" ,     new radioslotlist() { Slot_map = { "COMM1", "COMM2", ""} } },
                    {"F-16C_50" ,   new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "VHF Radio AN/ARC-222", "" } } },
                    {"Yak-52" ,     new radioslotlist() { Slot_map = { "Baklan-5", "", "" } } },

                    {"Mi-24P" ,     new radioslotlist() { Slot_map = { "R-863", "R-828", "Jadro-1A", "R_852" } } },
                    {"AH-64D" ,     new radioslotlist() { Slot_map = { "VHF AM", "CB UHF", "FM1: ARC-201D" } } },
                    {"MiG-19P" ,    new radioslotlist() { Slot_map = { "RSIU-4V", "", "" } } },
                    {"JF-17" ,      new radioslotlist() { Slot_map = { "COMM1 VHF Radio", "COMM2 UHF Radio", "" } } },
                    {"I-16" ,       new radioslotlist() { Slot_map = { "Baklan 5", "", "" } } },
                    {"MosquitoFBMkVI" ,   new radioslotlist() { Slot_map = { "T.1154N", "SCR522A", "" } } },
                    {"Fw-190A8" ,   new radioslotlist() { Slot_map = { "FuG165ZY", "", "" } } },
                    {"P-47D" ,      new radioslotlist() { Slot_map = { "SCR522", "", "" } } },
                    {"CE-2" ,       new radioslotlist() { Slot_map = { "KY-197A", "", "" } } },
                    {"A-4E-C" ,     new radioslotlist() { Slot_map = { "AN/ARC-51BX", "", "" } } },

                    {"Mirage-F1" ,  new radioslotlist() { Slot_map = { "V/UHF (TRAP-136)", "UHF (TRAP-137B)", "" } } },
                    {"MB-339A" ,    new radioslotlist() { Slot_map = { "COMM1 Radio", "COMM2 Radio", "" } } },
                    {"F-15ESE" ,    new radioslotlist() { Slot_map = { "UHF1", "UHF2", ""} } }, //Pene
                    {"A-29B" ,      new radioslotlist() { Slot_map = { "V/UHF XT-6013", "V/UHF XT-6013", "V/UHF XT-6013" } } }, //Pene
                    {"UH-60L" ,     new radioslotlist() { Slot_map = { "VHF-FM Radio AN/ARC-201 (1)", "Direction Finder Set AN/ARN-149", "VHF Radio AN/ARC-186" } } }, //Pene
                    {"OH-6A" ,      new radioslotlist() { Slot_map = { "VHF Radio KX 155", "FM Radio", "" } } },
                    {"AH-6J" ,      new radioslotlist() { Slot_map = { "AnArc186 Radio", "AnArc210 FM Radio", "AnArc186 FM Radio" } } },
                    {"MH-6J" ,      new radioslotlist() { Slot_map = { "AnArc186 Radio", "AnArc210 FM Radio", "AnArc186 FM Radio" } } },
                    {"Hercules" ,   new radioslotlist() { Slot_map = { "", "CB UHF", ""} } }, //Pene
                    {"T-45" ,       new radioslotlist() { Slot_map = { "RADIO2", "RADIO1", ""} } }, //Pene
                    {"F-4E-45MC" ,  new radioslotlist() { Slot_map = { "UHF ARC-164", "", ""} } }, //Pene
                    {"OH58D" ,      new radioslotlist() { Slot_map = { "UHF AM", "VHF AM", "VHF FM2" } } }, //Pene
                    {"CH-47Fbl1" ,  new radioslotlist() { Slot_map = { "VHF ARC-186", "CB UHF", "FM1: ARC-201D" } } }, //Pene updated to refect Chunk2
                    {"F-16I" ,      new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "VHF Radio AN/ARC-222", "" } } },
                    {"F-16D_50" ,   new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "VHF Radio AN/ARC-222", "" } } },
                    {"F-16D_50_NS", new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "VHF Radio AN/ARC-222", "" } } },
                    {"F-16D_52",    new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "VHF Radio AN/ARC-222", "" } } },
                    {"F-16D_52_NS", new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "VHF Radio AN/ARC-222", "" } } },
                    {"F-16D_Barak_40" ,      new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "VHF Radio AN/ARC-222", "" } } },
                    {"F-16D_Barak_30" ,      new radioslotlist() { Slot_map = { "UHF Radio AN/ARC-164", "VHF Radio AN/ARC-222", "" } } },
                    {"FA-18E",      new radioslotlist() { Slot_map = { "COMM1: ARC-210", "COMM2: ARC-210", ""} } },
                    {"FA-18F",      new radioslotlist() { Slot_map = { "COMM1: ARC-210", "COMM2: ARC-210", ""} } },
                    {"EA-18G",      new radioslotlist() { Slot_map = { "COMM1: ARC-210", "COMM2: ARC-210", ""} } },
                    {"F4U-1D" ,     new radioslotlist() { Slot_map = { "R-ARC5", "", ""} } },
                    {"MiG-29 Fulcrum" ,     new radioslotlist() { Slot_map = { "VHF/UHF R-862", "VHF R-855UM", "" } } },
                    {"C-130J-30" ,  new radioslotlist() { Slot_map = { "INTERCOM", "UHF-1", "UHF-2", "VHF-1", "VHF-2", "HF-1", "HF-2", "VHF AM(ARC-210)", "PVT" } } },
                    {"F-100D" ,     new radioslotlist() { Slot_map = { "Radio AN/ARC-34", "", ""} } },
                    {"F-104" ,      new radioslotlist() { Slot_map = { "UHF (ARC-552)", "EMERGENCY UHF (TR-3)", "" } } },
                    {"F-22A" ,      new radioslotlist() { Slot_map = { "VHF AM", "UHF", "VHF FM" } } }, //Pene WIP
                    {"F-8E-Crusader" , new radioslotlist() { Slot_map = { "Crusader UHF ARC-27A", "", "" } } },

                };

                public static Dictionary<string, radioslotlist> mapping_SRS = new Dictionary<string, radioslotlist>() //Radio names to be displayed when in SRS PTT Mode 
                {
                    {"----" , new radioslotlist() { Slot_map = {"SRS 1", "SRS 2", "SRS 3" } } },

                    {"A-10A" ,      new radioslotlist() { Slot_map = { "AN/ARC-186(V)", "AN/ARC-164 UHF", "AN/ARC-186(V)FM" } } },
                    {"F-15C" ,      new radioslotlist() { Slot_map = { "AN/ARC-164 UHF 1", "AN/ARC-164 UHF 2", "[AN/ARC-186(V)]" } } },
                    {"Su-25" ,      new radioslotlist() { Slot_map = { "R-862", "R-828", "" } } },
                    {"Su-25T" ,     new radioslotlist() { Slot_map = { "R-862", "R-828", "" } } },
                    {"F-86F Sabre" ,new radioslotlist() { Slot_map = { "AN/ARC-27", "", "" } } },
                    {"Ka-50" ,      new radioslotlist() { Slot_map = { "R-800L14 VHF/UHF", "R-828", "[SPU-9 SW]" } } },
                    {"Mi-8MT" ,     new radioslotlist() { Slot_map = { "R-863", "JADRO-1A", "R-828" } } },
                    {"UH-1H" ,      new radioslotlist() { Slot_map = { "Interphone", "AN/ARC-131", "AN/ARC-51BX - UHF", "AN/ARC-134",  } } },
                    {"A-10C" ,      new radioslotlist() { Slot_map = { "AN/ARC-210(G5)", "AN/ARC-164", "AN/ARC-186(V)" } } },
                    {"TF-51D" ,     new radioslotlist() { Slot_map = { "SCR522A", "", "" } } },
                    {"MiG-15Bis" ,  new radioslotlist() { Slot_map = { "RSI-6K", "", "" } } },
                    {"Su-27" ,      new radioslotlist() { Slot_map = { "R-800", "R-864", "" } } },
                    {"Hawk" ,       new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "ARI 23259/1", ""} } },
                    {"M-2000C" ,    new radioslotlist() { Slot_map = { "TRT ERA 7000 V/UHF", "TRT ERA 7200 UHF", ""} } },

                    {"artillery_commander",new radioslotlist() { Slot_map = { "CA UHF/VHF", "CA UHF/VHF", "CA FM" } } },
                    {"FA-18C_hornet", new radioslotlist() { Slot_map = { "AN/ARC-210 V/UHF", "AN/ARC-210 V/UHF", ""} } },
                    {"F-14" ,       new radioslotlist() { Slot_map = { "AN/ARC-159 UHF", "AN/ARC-182 V/UHF","" } } },
                    {"F-14B" ,      new radioslotlist() { Slot_map = { "AN/ARC-159 UHF", "AN/ARC-182 V/UHF", "" } } },
                    {"F-14BU" ,     new radioslotlist() { Slot_map = { "AN/ARC-159 UHF", "AN/ARC-182 V/UHF", "" } } },
                    {"AJS37" ,      new radioslotlist() { Slot_map = { "FR 22", "FR 24", "" } } },
                    {"F-5E-3" ,     new radioslotlist() { Slot_map = { "AN/ARC-164", "", "" } } },
                    {"F-5E-3_FC" ,  new radioslotlist() { Slot_map = { "AN/ARC-164", "", "" } } }, // Adds Flaming Cliffs version
                    {"P-51D" ,      new radioslotlist() { Slot_map = { "SCR522A", "", "" } } },
                    {"SpitfireLFMkIX",new radioslotlist() { Slot_map = { "A.R.I. 1063", "", "" } } },
                    {"C-101" ,      new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-134", ""} } },
                    {"Bf-109K-4" ,  new radioslotlist() { Slot_map = { "FuG 16ZY", "", "" } } },
                    {"FW-190D9" ,   new radioslotlist() { Slot_map = { "FuG 16ZY", "", "" } } },
                    {"Su-33" ,      new radioslotlist() { Slot_map = { "R-800", "R-864", "" } } },
                    {"MiG-21Bis" ,  new radioslotlist() { Slot_map = { "R-832", "", "" } } },
                    {"L-39ZA" ,     new radioslotlist() { Slot_map = { "R-832M", "", "" } } },
                    {"L-39C" ,      new radioslotlist() { Slot_map = { "R-832M", "", "" } } },
                    {"SA342M" ,     new radioslotlist() { Slot_map = { "TRAP 138A", "UHF TRA 6031", "TRC 9600 PR4G" } } },
                    {"SA342L" ,     new radioslotlist() { Slot_map = { "TRAP 138A", "UHF TRA 6031", "TRC 9600 PR4G" } } },
                    {"MiG-29" ,     new radioslotlist() { Slot_map = { "R-862", "", "" } } },
                    {"J-11A" ,      new radioslotlist() { Slot_map = { "R-862", "", "" } } },
                    {"AV8BNA" ,     new radioslotlist() { Slot_map = { "ARC-210(1) V/UHF", "ARC-210(2) V/UHF", ""} } },
                    {"F-16C_50" ,   new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-222 VHF", "" } } },
                    {"Yak-52" ,     new radioslotlist() { Slot_map = {"Baklan 5", "", "" } } },

                    {"Mi-24P" ,     new radioslotlist() { Slot_map = { "R-863", "R-828", "Jadro-1A", "R_852" } } },
                    {"AH-64D" ,     new radioslotlist() { Slot_map = { "ARC-186(V) VHF", "ARC-164(V) UHF", "ARC-210D V/UHF" } } },
                    {"MiG-19P" ,    new radioslotlist() { Slot_map = { "RSIU-4V", "", "" } } },
                    {"JF-17" ,      new radioslotlist() { Slot_map = { " R&S M3AR (VHF)", " R&S M3AR (UHF/DL)", "" } } },
                    {"I-16" ,       new radioslotlist() { Slot_map = { "SRS Radio 1", "SRS Radio 2", "SRS Radio 3" } } },
                    {"MosquitoFBMkVI" ,   new radioslotlist() { Slot_map = { "SCR522A", "[AN/ARC-186(V)]", "[AN/ARC-164 UHF]" } } },
                    {"Fw-190A8" ,   new radioslotlist() { Slot_map = { "FuG 16ZY", "", "" } } },
                    {"P-47D" ,      new radioslotlist() { Slot_map = { "SCR522", "", "" } } },
                    {"CE-2" ,       new radioslotlist() { Slot_map = { "KY-197A", "", "" } } },
                    {"A-4E-C" ,     new radioslotlist() { Slot_map = { "AN/ARC-51BX", "[AN/ARC-164(U)]", "[AN/ARC-186(V)FM]" } } },

                    {"Mirage-F1" ,  new radioslotlist() { Slot_map = { "TRAP 136 V/UHF", "TRAP 137B UHF", "" } } },
                    {"MB-339A" ,    new radioslotlist() { Slot_map = { "COMM1 VHF Radio", "COMM2 UHF Radio", "" } } },
                    {"F-15ESE" ,    new radioslotlist() { Slot_map = { "AN/ARC-164", "AN/ARC-210 G5", ""} } },
                    {"A-29B" ,      new radioslotlist() { Slot_map = { "AN/ARC-150V", "SRT-651/N", ""} } },
                    {"UH-60L" ,     new radioslotlist() { Slot_map = { "[AN/ARC-201]", "AN/ARN-149 DF", "AN/ARC-186" } } },
                    {"OH-6A" ,      new radioslotlist() { Slot_map = { "AN/ARC-51", "AN/ARC-54", "" } } },
                    {"AH-6J" ,      new radioslotlist() { Slot_map = { "AN/ARC-186", "AN/ARC-182", "AN/ARC-210" } } },
                    {"MH-6J" ,      new radioslotlist() { Slot_map = { "AN/ARC-186", "AN/ARC-182", "AN/ARC-210" } } },
                    {"Hercules" ,   new radioslotlist() { Slot_map = { "", "AN/ARC-164", ""} } },
                    {"T-45" ,       new radioslotlist() { Slot_map = { "AN/ARC-182 1", "AN/ARC-182 2", ""} } }, //Pene WIP
                    {"F-4E-45MC" ,  new radioslotlist() { Slot_map = { "UHF ARC-164", "", ""} } }, //Pene
                    {"OH58D" ,      new radioslotlist() { Slot_map = { "AN/ARC-231(U)", "AN/ARC-231(V)", "AN/ARC-231(FM)" } } },
                    {"CH-47Fbl1" ,  new radioslotlist() { Slot_map = { "AN/ARC-186(V)", "AN/ARC-164(U)", "AN/ARC-210D(FM)" } } }, 
                    {"F-16I" ,      new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-222 VHF", "" } } },
                    {"F-16D_50" ,   new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-222 VHF", "" } } },
                    {"F-16D_50_NS", new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-222 VHF", "" } } },
                    {"F-16D_52",    new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-222 VHF", "" } } },
                    {"F-16D_52_NS", new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-222 VHF", "" } } },
                    {"F-16D_Barak_40" ,      new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-222 VHF", "" } } },
                    {"F-16D_Barak_30" ,      new radioslotlist() { Slot_map = { "AN/ARC-164 UHF", "AN/ARC-222 VHF", "" } } },
                    {"FA-18E",      new radioslotlist() { Slot_map = { "AN/ARC-210 G5 V/UHF", "AN/ARC-210 V/UHF G5", "" } } },
                    {"FA-18F",      new radioslotlist() { Slot_map = { "AN/ARC-210 G5 V/UHF", "AN/ARC-210 V/UHF G5", "" } } },
                    {"EA-18G",      new radioslotlist() { Slot_map = { "AN/ARC-210 G5 V/UHF", "AN/ARC-210 V/UHF G5", "" } } },
                    {"F4U-1D" ,     new radioslotlist() { Slot_map = { "ARC-5", "", ""} } },
                    {"MiG-29 Fulcrum" ,     new radioslotlist() { Slot_map = { "VHF/UHF R-862", "", "" } } },           
                    {"C-130J-30" ,  new radioslotlist() { Slot_map = { "Intercom", "AN/ARC-164 UHF1", "AN/ARC-164 UHF2", "AN/ARC-222 VHF1", "AN/ARC-222 VHF2", "AN/ARC-190  HF1", "AN/ARC-190 HF2", "AN/ARC-210 SAT", "PVT" } } },
                    {"F-100D" ,     new radioslotlist() { Slot_map = { "AN/ARC-34", "", ""} } },
                    {"F-104" ,      new radioslotlist() { Slot_map = { "UHF (ARC-552)", "EMER UHF (TR-3)", "" } } },
                    {"F-22A" ,      new radioslotlist() { Slot_map = { "AN/ARC-210 G5 V/UHF", "AN/ARC-210 V/UHF G5", "VHF FM" } } }, //Pene WIP
                    {"F-8E-Crusader" , new radioslotlist() { Slot_map = { "AN/ARC-27A", "", "" } } },
                };
            }


            public static void PTT_SetConfigMulti_SRS()
            {

                try
                {

                    PTT_ResetConfig();

                    if (State.currentstate.radios == null || State.currentstate.radios.Count.Equals(0)) // FC3
                    {

                        PTT_TXAssignmentDefault();

                        DCSmodule module = null;

                        if (!State.currentstate.id.Equals(null))
                        {
                            module = DCSmodules.findmodulebyid(State.currentstate.id);
                        }

                        if (module.Equals(null))
                        {
                            module = DCSmodules.LookupTable["----"];
                        }

                        radioslotlist radiolist_Def = maps.mapping_Ref[module.Id];
                        radioslotlist radiolist_SRS = maps.mapping_SRS[module.Id];

                        //TX1
                        TXNodes.TX1.radios[0].name = radiolist_SRS.Slot_map[0];
                        if (TXNodes.TX1.radios[0].name.Equals(""))
                        {
                            TXNodes.TX1.enabled = false;
                        }
                        if (TXNodes.TX1.radios[0].name.Contains("[") && TXNodes.TX1.radios[0].name.Contains("]"))
                        {
                            TXNodes.TX1.radios[0].name = TXNodes.TX1.radios[0].name.TrimStart('[').TrimEnd(']');
                            TXNodes.TX1.radios[0].isSRSserver = true;
                        }

                        //TX2
                        TXNodes.TX2.radios[0].name = radiolist_SRS.Slot_map[1];
                        if (TXNodes.TX2.radios[0].name.Equals(""))
                        {
                            TXNodes.TX2.enabled = false;
                        }
                        if (TXNodes.TX2.radios[0].name.Contains("[") && TXNodes.TX2.radios[0].name.Contains("]"))
                        {
                            TXNodes.TX2.radios[0].name = TXNodes.TX2.radios[0].name.TrimStart('[').TrimEnd(']');
                            TXNodes.TX2.radios[0].isSRSserver = true;
                        }

                        //TX3
                        TXNodes.TX3.radios[0].name = radiolist_SRS.Slot_map[2];
                        if (TXNodes.TX3.radios[0].name.Equals(""))
                        {
                            TXNodes.TX3.enabled = false;
                        }
                        if (TXNodes.TX3.radios[0].name.Contains("[") && TXNodes.TX3.radios[0].name.Contains("]"))
                        {
                            TXNodes.TX3.radios[0].name = TXNodes.TX3.radios[0].name.TrimStart('[').TrimEnd(']');
                            TXNodes.TX3.radios[0].isSRSserver = true;
                        }

                        State.radiocount = 3;
                        TXNodes.TX4.enabled = State.currentstate.easycomms;

                        return;
                    }
                    else // non-FC3
                    {

                        bool allocatedRadio1 = false;
                        bool allocatedRadio2 = false;
                        bool allocatedRadio3 = false;
                        bool allocatedINT = false;

                        DCSmodule module = null;

                        if (!State.currentstate.id.Equals(null))
                        {
                            module = DCSmodules.findmodulebyid(State.currentstate.id);
                        }

                        if (module.Equals(null))
                        {
                            module = DCSmodules.LookupTable["----"];
                        }

                        radioslotlist radiolist_Ref = maps.mapping_Ref[module.Id];
                        radioslotlist radiolist_SRS = maps.mapping_SRS[module.Id];

                        State.radiocount = 0;

                        foreach (Server.RadioDevice radiounit in State.currentstate.radios)
                        {

                            bool deviceallocated = false;
                            string normalizedRadioUnitName = NormalizeRadioName(radiounit.displayName); //Normalize the radio unit name to avoid issues with multiple radio types and naming conventions

                            // Interphone -> TX5
                            if (!deviceallocated & !allocatedINT & radiounit.intercom)
                            {
                                TXNodes.TX5.enabled = true;
                                TXNodes.TX5.number = radiounit.deviceid;
                                TXNodes.TX5.radios = TXConfigs.SNGL_RADIO_INT;

                                RadioDevices.INT.isavailable = radiounit.isavailable;
                                RadioDevices.INT.deviceid = radiounit.deviceid;
                                RadioDevices.INT.name = radiounit.displayName;
                                RadioDevices.INT.intercom = radiounit.intercom;
                                RadioDevices.INT.AM = radiounit.AM;
                                RadioDevices.INT.FM = radiounit.FM;
                                RadioDevices.INT.on = radiounit.on;
                                RadioDevices.INT.frequency = radiounit.frequency.ToString();
                                RadioDevices.INT.modulation = radiounit.modulation;

                                deviceallocated = true;
                                allocatedINT = true;
                                // int is not part of radio count
                            }

                            // TX1 
                            if (!deviceallocated && IsRadioNameMatch(NormalizeRadioName(radiolist_Ref.Slot_map[0]), normalizedRadioUnitName))
                            {

                                TXNodes.TX1.enabled = true;
                                TXNodes.TX1.number = radiounit.deviceid;
                                TXNodes.TX1.radios = TXConfigs.SNGL_RADIO_Radio1;

                                RadioDevices.Radio1.isavailable = radiounit.isavailable;
                                RadioDevices.Radio1.deviceid = radiounit.deviceid;
                                RadioDevices.Radio1.name = radiolist_SRS.Slot_map[0];
                                RadioDevices.Radio1.intercom = radiounit.intercom;
                                RadioDevices.Radio1.AM = radiounit.AM;
                                RadioDevices.Radio1.FM = radiounit.FM;
                                RadioDevices.Radio1.on = radiounit.on;
                                RadioDevices.Radio1.frequency = radiounit.frequency.ToString();
                                RadioDevices.Radio1.modulation = radiounit.modulation;

                                RadioDevices.Radio1.isSRSserver = false;

                                deviceallocated = true;
                                allocatedRadio1 = true;
                                State.radiocount = State.radiocount + 1;
                            }


                            // TX2
                            if (!deviceallocated && IsRadioNameMatch(NormalizeRadioName(radiolist_Ref.Slot_map[1]), normalizedRadioUnitName))
                            {

                                TXNodes.TX2.enabled = true;
                                TXNodes.TX2.number = radiounit.deviceid;
                                TXNodes.TX2.radios = TXConfigs.SNGL_RADIO_Radio2;

                                RadioDevices.Radio2.isavailable = radiounit.isavailable;
                                RadioDevices.Radio2.deviceid = radiounit.deviceid;
                                RadioDevices.Radio2.name = radiolist_SRS.Slot_map[1];
                                RadioDevices.Radio2.intercom = radiounit.intercom;
                                RadioDevices.Radio2.AM = radiounit.AM;
                                RadioDevices.Radio2.FM = radiounit.FM;
                                RadioDevices.Radio2.on = radiounit.on
                                    || (!string.IsNullOrWhiteSpace(State.currentstate.id)
                                        && State.currentstate.id.IndexOf("F-104", StringComparison.OrdinalIgnoreCase) >= 0
                                        && radiounit.isavailable
                                        && (radiounit.deviceid.Equals(7)
                                            || (!string.IsNullOrWhiteSpace(radiounit.displayName)
                                                && (radiounit.displayName.IndexOf("TR-3", StringComparison.OrdinalIgnoreCase) >= 0
                                                    || radiounit.displayName.IndexOf("EMERGENCY UHF", StringComparison.OrdinalIgnoreCase) >= 0))));
                                RadioDevices.Radio2.frequency = radiounit.frequency.ToString();
                                RadioDevices.Radio2.modulation = radiounit.modulation;

                                RadioDevices.Radio2.isSRSserver = false;

                                deviceallocated = true;
                                allocatedRadio2 = true;
                                State.radiocount = State.radiocount + 1;
                            }


                            // TX3
                            if (!deviceallocated && IsRadioNameMatch(NormalizeRadioName(radiolist_Ref.Slot_map[2]), normalizedRadioUnitName))
                            {
                                TXNodes.TX3.enabled = true;
                                TXNodes.TX3.number = radiounit.deviceid;
                                TXNodes.TX3.radios = TXConfigs.SNGL_RADIO_Radio3;

                                RadioDevices.Radio3.isavailable = radiounit.isavailable;
                                RadioDevices.Radio3.deviceid = radiounit.deviceid;
                                RadioDevices.Radio3.name = radiolist_SRS.Slot_map[2];
                                RadioDevices.Radio3.intercom = radiounit.intercom;
                                RadioDevices.Radio3.AM = radiounit.AM;
                                RadioDevices.Radio3.FM = radiounit.FM;
                                RadioDevices.Radio3.on = radiounit.on;
                                RadioDevices.Radio3.frequency = radiounit.frequency.ToString();
                                RadioDevices.Radio3.modulation = radiounit.modulation;

                                RadioDevices.Radio3.isSRSserver = false;

                                deviceallocated = true;
                                allocatedRadio3 = true;
                                State.radiocount = State.radiocount + 1;
                            }

                            //Log.Write($"Evaluating radio: {radiounit.displayName}, Device ID: {radiounit.deviceid}", Colors.Text);
                            //Log.Write($"Mapping_Ref TX1: {radiolist_Ref.Slot_map[0]}, TX2: {radiolist_Ref.Slot_map[1]}", Colors.Text);

                        }

                        if (!allocatedRadio1)
                        {
                            TXNodes.TX1.radios = TXConfigs.SNGL_RADIO_Radio1;
                            TXNodes.TX1.radios[0].name = radiolist_SRS.Slot_map[0];
                            TXNodes.TX1.enabled = true;
                            if (TXNodes.TX1.radios[0].name.Equals(""))
                            {
                                TXNodes.TX1.enabled = false;
                            }
                            if (TXNodes.TX1.radios[0].name.Contains("[") && TXNodes.TX1.radios[0].name.Contains("]"))
                            {
                                TXNodes.TX1.radios[0].name = TXNodes.TX1.radios[0].name.TrimStart('[').TrimEnd(']');
                                TXNodes.TX1.radios[0].isSRSserver = true;
                            }
                            allocatedRadio1 = true;
                        }

                        if (!allocatedRadio2)
                        {
                            TXNodes.TX2.radios = TXConfigs.SNGL_RADIO_Radio2;
                            TXNodes.TX2.radios[0].name = radiolist_SRS.Slot_map[1];
                            TXNodes.TX2.enabled = true;
                            if (TXNodes.TX2.radios[0].name.Equals(""))
                            {
                                TXNodes.TX2.enabled = false;
                            }
                            if (TXNodes.TX2.radios[0].name.Contains("[") && TXNodes.TX2.radios[0].name.Contains("]"))
                            {
                                TXNodes.TX2.radios[0].name = TXNodes.TX2.radios[0].name.TrimStart('[').TrimEnd(']');
                                TXNodes.TX2.radios[0].isSRSserver = true;
                            }
                            allocatedRadio2 = true;
                        }

                        if (!allocatedRadio3)
                        {
                            TXNodes.TX3.radios = TXConfigs.SNGL_RADIO_Radio3;
                            TXNodes.TX3.radios[0].name = radiolist_SRS.Slot_map[2];
                            TXNodes.TX3.enabled = true;
                            if (TXNodes.TX3.radios[0].name.Equals(""))
                            {
                                TXNodes.TX3.enabled = false;
                            }
                            if (TXNodes.TX3.radios[0].name.Contains("[") && TXNodes.TX3.radios[0].name.Contains("]"))
                            {
                                TXNodes.TX3.radios[0].name = TXNodes.TX3.radios[0].name.TrimStart('[').TrimEnd(']');
                                TXNodes.TX3.radios[0].isSRSserver = true;
                            }
                            allocatedRadio3 = true;
                        }

                        // TX4
                        TXNodes.TX4.radios = TXConfigs.ALL_RADIOS_AUTO;
                        TXNodes.TX4.enabled = State.currentstate.easycomms;

                        //TX6
                        TXNodes.TX6.radios = TXConfigs.SNGL_RADIO_AUX;
                        TXNodes.TX6.enabled = true;

                    }
                }
                catch (Exception e)
                {
                    Log.Write("SRS mapping: " + e.Message + e.StackTrace, Colors.Inline);
                }
            }

            public static void PTT_SetConfigSingle_SRS()
            {

                if (PTT.IsPTTUseSingleRadioSelection())
                {
                    PTT_SetConfigMultiSingle_SRS();
                    return;
                }

                PTT_SetConfigMulti_SRS();

                TXNodes.TX1.enabled = false;
                TXNodes.TX2.enabled = false;
                TXNodes.TX3.enabled = false;
                TXNodes.TX4.enabled = false;
                TXNodes.TX5.enabled = true;//use true to have singkle hotkey and TX5 for intercom in addition
                TXNodes.TX6.enabled = false;

                switch (State.activeconfig.SingleHotkey)
                {
                    case "TX1":
                        TXNodes.TX1 = new TXNode() { name = "TX1", enabled = true, radios = TXConfigs.ALL_RADIOS_SEL };
                        break;
                    case "TX2":
                        TXNodes.TX2 = new TXNode() { name = "TX2", enabled = true, radios = TXConfigs.ALL_RADIOS_SEL };
                        break;
                    case "TX3":
                        TXNodes.TX3 = new TXNode() { name = "TX3", enabled = true, radios = TXConfigs.ALL_RADIOS_SEL };
                        break;
                    case "TX4":
                        TXNodes.TX4 = new TXNode() { name = "TX4", enabled = true, radios = TXConfigs.ALL_RADIOS_SEL };
                        break;
                    case "TX5":
                        TXNodes.TX5 = new TXNode() { name = "TX5", enabled = true, radios = TXConfigs.ALL_RADIOS_SEL };
                        break;
                    case "TX6":
                        TXNodes.TX6 = new TXNode() { name = "TX6", enabled = true, radios = TXConfigs.ALL_RADIOS_SEL };
                        break;
                    default:
                        TXNodes.TX1 = new TXNode() { name = "TX1", enabled = true, radios = TXConfigs.ALL_RADIOS_SEL };
                        break;
                }
            }

            public static void PTT_SetConfigMultiSingle_SRS()
            {
                TXNodes.TX1.enabled = false;
                TXNodes.TX2.enabled = false;
                TXNodes.TX3.enabled = false;
                TXNodes.TX4.enabled = false;
                TXNodes.TX5.enabled = false;
                TXNodes.TX6.enabled = false;

                Server.RadioDevice selectedRadio = State.currentstate.radios
                    .FirstOrDefault(radio => radio.isselected)
                    ?? State.currentstate.radios.FirstOrDefault(radio => !radio.intercom)
                    ?? State.currentstate.radios.FirstOrDefault();

                if (selectedRadio == null)
                {
                    return;
                }

                DCSmodule module = null;

                if (!State.currentstate.id.Equals(null))
                {
                    module = DCSmodules.findmodulebyid(State.currentstate.id);
                }

                if (module.Equals(null))
                {
                    module = DCSmodules.LookupTable["----"];
                }

                radioslotlist radiolist_Ref = maps.mapping_Ref[module.Id];
                radioslotlist radiolist_SRS = maps.mapping_SRS[module.Id];

                string selectedName = selectedRadio.displayName;
                string normalizedSelectedName = NormalizeRadioName(selectedName);
                int selectedIndex = radiolist_Ref.Slot_map.FindIndex(slot => IsRadioNameMatch(NormalizeRadioName(slot), normalizedSelectedName));
                if (selectedIndex >= 0 && selectedIndex < radiolist_SRS.Slot_map.Count)
                {
                    selectedName = radiolist_SRS.Slot_map[selectedIndex];
                }

                if (selectedName.Length > 16)
                {
                    selectedName = selectedName.Substring(selectedName.Length - 16, 16);
                }

                RadioDevices.SEL.deviceid = selectedRadio.deviceid;
                RadioDevices.SEL.isavailable = selectedRadio.isavailable;
                RadioDevices.SEL.intercom = selectedRadio.intercom;
                RadioDevices.SEL.AM = selectedRadio.AM;
                RadioDevices.SEL.FM = selectedRadio.FM;
                RadioDevices.SEL.on = selectedRadio.on
                    || (!string.IsNullOrWhiteSpace(State.currentstate.id)
                        && State.currentstate.id.IndexOf("F-104", StringComparison.OrdinalIgnoreCase) >= 0
                        && selectedRadio.isavailable
                        && (selectedRadio.deviceid.Equals(7)
                            || (!string.IsNullOrWhiteSpace(selectedRadio.displayName)
                                && (selectedRadio.displayName.IndexOf("TR-3", StringComparison.OrdinalIgnoreCase) >= 0
                                    || selectedRadio.displayName.IndexOf("EMERGENCY UHF", StringComparison.OrdinalIgnoreCase) >= 0))));
                RadioDevices.SEL.frequency = selectedRadio.frequency.ToString();
                RadioDevices.SEL.modulation = selectedRadio.modulation;
                RadioDevices.SEL.name = selectedName;
                RadioDevices.SEL.isSRSserver = false;

                if (RadioDevices.SEL.name.Contains("[") && RadioDevices.SEL.name.Contains("]"))
                {
                    RadioDevices.SEL.name = RadioDevices.SEL.name.TrimStart('[').TrimEnd(']');
                    RadioDevices.SEL.isSRSserver = true;
                }

                Server.RadioDevice intercomRadio = State.currentstate.radios.FirstOrDefault(radio => radio.intercom);
                bool hasIntercom = intercomRadio != null;

                TXNodes.TX5.enabled = true;
                TXNodes.TX5.radios = TXConfigs.SNGL_RADIO_INT;

                RadioDevices.INT.isavailable = hasIntercom ? intercomRadio.isavailable : true;
                RadioDevices.INT.deviceid = hasIntercom ? intercomRadio.deviceid : 0;
                RadioDevices.INT.name = "INT";
                RadioDevices.INT.intercom = true;
                RadioDevices.INT.AM = false;
                RadioDevices.INT.FM = false;
                RadioDevices.INT.on = hasIntercom ? intercomRadio.on : true;
                RadioDevices.INT.frequency = "";
                RadioDevices.INT.modulation = "";
                RadioDevices.INT.isSRSserver = false;
                TXNodes.TX5.number = RadioDevices.INT.deviceid;

                List<RadioDevice> radios = new List<RadioDevice>() { RadioDevices.SEL };
                State.radiocount = State.currentstate.radios.Count - 1;

                bool preserveCurrentTX = State.transmitting && State.currentTXnode != null && State.currentTXnode.Equals(TXNodes.TX5);

                switch (State.activeconfig.SingleHotkey)
                {
                    case "TX1":
                        TXNodes.TX1 = new TXNode() { name = "TX1", enabled = true, radios = radios };
                        if (!preserveCurrentTX)
                        {
                            State.currentTXnode = TXNodes.TX1;
                        }
                        break;
                    case "TX2":
                        TXNodes.TX2 = new TXNode() { name = "TX2", enabled = true, radios = radios };
                        if (!preserveCurrentTX)
                        {
                            State.currentTXnode = TXNodes.TX2;
                        }
                        break;
                    case "TX3":
                        TXNodes.TX3 = new TXNode() { name = "TX3", enabled = true, radios = radios };
                        if (!preserveCurrentTX)
                        {
                            State.currentTXnode = TXNodes.TX3;
                        }
                        break;
                    case "TX4":
                        TXNodes.TX4 = new TXNode() { name = "TX4", enabled = true, radios = radios };
                        if (!preserveCurrentTX)
                        {
                            State.currentTXnode = TXNodes.TX4;
                        }
                        break;
                    case "TX5":
                        if (!preserveCurrentTX)
                        {
                            State.currentTXnode = TXNodes.TX5;
                        }
                        break;
                    case "TX6":
                        TXNodes.TX6 = new TXNode() { name = "TX6", enabled = true, radios = radios };
                        if (!preserveCurrentTX)
                        {
                            State.currentTXnode = TXNodes.TX6;
                        }
                        break;
                    default:
                        TXNodes.TX1 = new TXNode() { name = "TX1", enabled = true, radios = radios };
                        if (!preserveCurrentTX)
                        {
                            State.currentTXnode = TXNodes.TX1;
                        }
                        break;
                }
            }


            private static string NormalizeRadioName(string name)
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    return string.Empty;
                }

                return new string(name
                    .Where(character => char.IsLetterOrDigit(character))
                    .Select(character => char.ToLowerInvariant(character))
                    .ToArray());
            }

            private static bool IsRadioNameMatch(string normalizedA, string normalizedB)
            {
                if (string.IsNullOrEmpty(normalizedA) || string.IsNullOrEmpty(normalizedB))
                {
                    return false;
                }

                if (normalizedA.Equals(normalizedB, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                string DetectBand(string normalizedName)
                {
                    if (normalizedName.Contains("vhf")) return "vhf";
                    if (normalizedName.Contains("uhf")) return "uhf";
                    if (normalizedName.Contains("hf")) return "hf";
                    return string.Empty;
                }

                // Prevent false positives like HF1 matching UHF1/VHF1 by substring.
                string bandA = DetectBand(normalizedA);
                string bandB = DetectBand(normalizedB);
                if (!string.IsNullOrEmpty(bandA) && !string.IsNullOrEmpty(bandB) && !bandA.Equals(bandB, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return normalizedA.Contains(normalizedB)
                    || normalizedB.Contains(normalizedA);
            }

        }
    }
}
