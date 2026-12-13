using System;
using System.Collections.Generic;

namespace ResortEmpire
{
    /// <summary>
    /// Ktoré nápovedy prvého hrania už hráč videl (NFR-09). Každá sa ukáže raz;
    /// stav sa ukladá spolu s hrou a New Game ho vynuluje.
    /// </summary>
    public static class HintProgress
    {
        public const string FirstStart = "first_start";
        public const string FirstBottleneck = "first_bottleneck";
        public const string FirstUpgrade = "first_upgrade";
        public const string FirstArea = "first_area";

        private static readonly HashSet<string> shown = new HashSet<string>();

        /// <summary>Vyvolá sa po každej zmene zoznamu zobrazených nápovied.</summary>
        public static event Action Changed;

        public static bool HasShown(string hintId)
        {
            return !string.IsNullOrEmpty(hintId) && shown.Contains(hintId);
        }

        /// <summary>Označí nápovedu za zobrazenú. Vráti true, ak ešte zobrazená nebola.</summary>
        public static bool MarkShown(string hintId)
        {
            if (string.IsNullOrEmpty(hintId) || !shown.Add(hintId))
                return false;

            Changed?.Invoke();
            return true;
        }

        /// <summary>Zobrazené nápovedy v abecednom poradí (stabilné poradie pre uloženie).</summary>
        public static List<string> GetShown()
        {
            var result = new List<string>(shown);
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        /// <summary>Nahradí stav uloženým zoznamom. Null znamená žiadnu zobrazenú nápovedu.</summary>
        public static void Restore(IEnumerable<string> hintIds)
        {
            shown.Clear();

            if (hintIds != null)
            {
                foreach (string hintId in hintIds)
                {
                    if (!string.IsNullOrEmpty(hintId))
                        shown.Add(hintId);
                }
            }

            Changed?.Invoke();
        }

        public static void Reset()
        {
            Restore(null);
        }
    }
}
