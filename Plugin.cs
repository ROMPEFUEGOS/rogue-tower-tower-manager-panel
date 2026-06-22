using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace TowerManagerPanel
{
    // Panel de gestion de torres para Rogue Tower.
    //
    // Abre con una tecla (F1 por defecto) un panel con:
    //   - A la IZQUIERDA: un boton por cada TIPO de torre que tienes (Ballista,
    //     Frost Keep, Poison Sprayer, ...), con cuantas tienes de cada uno.
    //   - A la DERECHA: la lista vertical de TODAS las torres del tipo elegido,
    //     mostrando el nivel de cada una y botones para subirlas de nivel
    //     (Vida / Armadura / Escudo, igual que el panel de cada torre) con su coste.
    //
    // Asi puedes subir el nivel de tus torres desde un unico sitio, sin tener que ir
    // pinchando una por una por el mapa. Tambien hay un boton "Subir todas" por tipo
    // y, manteniendo Mayus (Shift), cada compra sube de golpe varios niveles.
    //
    // No cambia ninguna mecanica del juego: solo llama a los mismos metodos que usa
    // el panel de torre del juego (Tower.BuyHealthLevel / BuyArmorLevel / BuyShieldLevel),
    // que ya comprueban el oro disponible. Si no hay oro, no hace nada.
    [BepInPlugin(GUID, "Tower Manager Panel", "1.0.0")]
    public class TowerManagerPanelPlugin : BaseUnityPlugin
    {
        public const string GUID = "com.fran.roguetower.towermanagerpanel";

        internal static ManualLogSource Log;
        internal static TowerManagerPanelPlugin Instance;

        // --- Config ---
        internal static ConfigEntry<bool> CfgEnabled;
        internal static ConfigEntry<KeyCode> CfgToggle;
        internal static ConfigEntry<int> CfgBulk;
        internal static ConfigEntry<bool> CfgBlockClick;
        internal static ConfigEntry<float> CfgScale;

        // --- Estado del panel ---
        internal static bool MenuOpen;
        internal static Rect WinRect = new Rect(20f, 60f, 620f, 580f);
        internal static float UiScale = 1f;
        private const int WindowId = 0x52544D50; // "RTMP"

        // Torres agrupadas por tipo (cache; se refresca cada poco mientras esta abierto).
        private static readonly Dictionary<TowerType, List<Tower>> ByType =
            new Dictionary<TowerType, List<Tower>>();
        private static readonly List<TowerType> OrderedTypes = new List<TowerType>();
        private static TowerType? _selected;
        private static float _nextRefresh;
        private Vector2 _scrollLeft, _scrollRight;

        // Lectura del oro privado de ResourceManager (solo para colorear/avisar; la
        // compra real ya la gestiona el juego). Si fallara, asumimos "hay de sobra".
        private static AccessTools.FieldRef<ResourceManager, int> _goldRef;

        // Nombres bonitos por tipo (cae al nombre del enum si no esta en el mapa).
        private static readonly Dictionary<TowerType, string> Names = new Dictionary<TowerType, string>
        {
            { TowerType.Crossbow, "Ballesta (Ballista)" },
            { TowerType.Morter, "Mortero" },
            { TowerType.TeslaCoil, "Bobina Tesla" },
            { TowerType.Frost, "Fortaleza Helada" },
            { TowerType.Obelisk, "Obelisco" },
            { TowerType.FlameThrower, "Lanzallamas" },
            { TowerType.PoisonSprayer, "Rociador de Veneno" },
            { TowerType.Siphon, "Sifon" },
            { TowerType.Radar, "Radar" },
            { TowerType.ParticleCannon, "Canon de Particulas" },
            { TowerType.DOT, "DOT" },
            { TowerType.Global, "Global" },
            { TowerType.Shredder, "Trituradora" },
            { TowerType.Encampment, "Campamento" },
            { TowerType.Lookout, "Atalaya" },
            { TowerType.VampireLair, "Guarida Vampirica" },
            { TowerType.Cannon, "Canon" },
            { TowerType.Monument, "Monumento" },
        };

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            CfgEnabled = Config.Bind("General", "Enabled", true,
                "Activa o desactiva el mod por completo.");
            CfgToggle = Config.Bind("General", "ToggleKey", KeyCode.F1,
                "Tecla para abrir/cerrar el panel de gestion de torres.");
            CfgBulk = Config.Bind("General", "BulkAmount", 10,
                "Cuantos niveles intenta subir de golpe cuando mantienes Mayus (Shift) al pulsar un boton de mejora, o al usar 'Subir todas'.");
            CfgBlockClick = Config.Bind("General", "BlockClickThrough", true,
                "Si es true, mientras el raton esta sobre el panel se ignora el clic del juego (para que al pulsar botones del panel no se seleccione/abra una torre por detras).");
            CfgScale = Config.Bind("General", "UIScale", 1f,
                "Escala del panel (1 = normal). Subelo si se ve pequeno en tu resolucion, p.ej. 1.25 o 1.5.");

            try { new Harmony(GUID).PatchAll(); }
            catch (Exception e) { Log.LogError("Fallo aplicando parches Harmony: " + e); }

            Log.LogInfo("Tower Manager Panel 1.0.0 cargado. Abre el panel con " + CfgToggle.Value + ".");
        }

        private void Update()
        {
            if (!CfgEnabled.Value) { MenuOpen = false; return; }

            try
            {
                if (Input.GetKeyDown(CfgToggle.Value))
                {
                    MenuOpen = !MenuOpen;
                    if (MenuOpen) Refresh(force: true);
                }

                // Si salimos de la partida (volvemos al menu), cerrar.
                if (MenuOpen && TowerManager.instance == null) MenuOpen = false;

                if (MenuOpen && Time.unscaledTime >= _nextRefresh) Refresh(force: false);
            }
            catch (Exception e) { Log.LogError("Update: " + e); }
        }

        // Reconstruye la lista de torres agrupada por tipo.
        private void Refresh(bool force)
        {
            _nextRefresh = Time.unscaledTime + 0.5f;
            if (TowerManager.instance == null) return;

            ByType.Clear();
            OrderedTypes.Clear();

            Tower[] all = UnityEngine.Object.FindObjectsOfType<Tower>();
            foreach (Tower t in all)
            {
                if (t == null) continue;
                if (!ByType.TryGetValue(t.towerType, out List<Tower> list))
                {
                    list = new List<Tower>();
                    ByType[t.towerType] = list;
                }
                list.Add(t);
            }

            // Orden estable de los tipos (segun el enum) y de las torres dentro de
            // cada tipo (por posicion en el mapa) para que la lista no "baile".
            foreach (TowerType type in (TowerType[])Enum.GetValues(typeof(TowerType)))
            {
                if (ByType.TryGetValue(type, out List<Tower> list) && list.Count > 0)
                {
                    list.Sort((a, b) =>
                    {
                        Vector3 pa = a.transform.position, pb = b.transform.position;
                        int c = pa.x.CompareTo(pb.x);
                        return c != 0 ? c : pa.z.CompareTo(pb.z);
                    });
                    OrderedTypes.Add(type);
                }
            }

            // Asegurar una seleccion valida.
            if (_selected == null || !ByType.ContainsKey(_selected.Value))
                _selected = OrderedTypes.Count > 0 ? OrderedTypes[0] : (TowerType?)null;
        }

        private static int Gold()
        {
            try
            {
                if (_goldRef == null) _goldRef = AccessTools.FieldRefAccess<ResourceManager, int>("gold");
                ResourceManager rm = ResourceManager.instance;
                return rm != null ? _goldRef(rm) : int.MaxValue;
            }
            catch { return int.MaxValue; }
        }

        // Coste del siguiente nivel para cada via, replicando la formula del juego:
        //   coste = (10 * level - floor(xp)) * upgradeCostMultiplier
        private static int CostHealth(Tower t) => (10 * t.level - (int)t.healthXP) * t.upgradeCostMultiplier;
        private static int CostArmor(Tower t) => (10 * t.level - (int)t.armorXP) * t.upgradeCostMultiplier;
        private static int CostShield(Tower t) => (10 * t.level - (int)t.shieldXP) * t.upgradeCostMultiplier;

        private static string DisplayName(TowerType type) =>
            Names.TryGetValue(type, out string n) ? n : type.ToString();

        // ¿El raton esta sobre el panel? (en coordenadas de GUI, teniendo en cuenta la escala)
        internal static bool MouseOver()
        {
            try
            {
                float s = UiScale <= 0f ? 1f : UiScale;
                Vector2 m = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / s;
                return WinRect.Contains(m);
            }
            catch { return false; }
        }

        // --- Acciones de mejora ---
        private static void Buy(Tower t, int via, int times)
        {
            for (int i = 0; i < times && t != null; i++)
            {
                int cost = via == 0 ? CostHealth(t) : via == 1 ? CostArmor(t) : CostShield(t);
                if (Gold() < cost) break;
                try
                {
                    if (via == 0) t.BuyHealthLevel();
                    else if (via == 1) t.BuyArmorLevel();
                    else t.BuyShieldLevel();
                }
                catch (Exception e) { Log.LogError("Buy: " + e); break; }
            }
        }

        // Sube la via mas barata que sea asequible, 'times' veces.
        private static void BuyCheapest(Tower t, int times)
        {
            for (int i = 0; i < times && t != null; i++)
            {
                int ch = CostHealth(t), ca = CostArmor(t), cs = CostShield(t);
                int via = 0; int min = ch;
                if (ca < min) { min = ca; via = 1; }
                if (cs < min) { min = cs; via = 2; }
                if (Gold() < min) break;
                Buy(t, via, 1);
            }
        }

        private static void FocusCamera(Tower t)
        {
            try
            {
                CameraController cc = CameraController.instance;
                if (cc == null || cc.firstPersonMode || t == null) return;
                Vector3 p = cc.transform.position;
                cc.transform.position = new Vector3(t.transform.position.x, p.y, t.transform.position.z);
            }
            catch (Exception e) { Log.LogError("FocusCamera: " + e); }
        }

        private void OnGUI()
        {
            if (!MenuOpen || !CfgEnabled.Value) return;
            if (TowerManager.instance == null) return;

            try
            {
                UiScale = CfgScale.Value <= 0f ? 1f : CfgScale.Value;
                Matrix4x4 old = GUI.matrix;
                GUI.matrix = Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1f));

                WinRect = GUILayout.Window(WindowId, WinRect, DrawWindow, "Gestor de Torres",
                    GUILayout.Width(620f), GUILayout.Height(580f));

                GUI.matrix = old;
            }
            catch (Exception e) { Log.LogError("OnGUI: " + e); }
        }

        private void DrawWindow(int id)
        {
            int bulk = Mathf.Max(1, CfgBulk.Value);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            int amount = shift ? bulk : 1;

            // Cabecera.
            GUILayout.BeginHorizontal();
            int totalTowers = 0;
            foreach (List<Tower> l in ByType.Values) totalTowers += l.Count;
            GUILayout.Label("Torres: " + totalTowers + "   |   Oro: " + GoldLabel());
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Cerrar (" + CfgToggle.Value + ")", GUILayout.Width(120f)))
                MenuOpen = false;
            GUILayout.EndHorizontal();

            GUILayout.Label("Mantén Mayús (Shift) para subir de " + bulk + " en " + bulk + ".");
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();

            // ---- Columna izquierda: tipos de torre ----
            GUILayout.BeginVertical(GUILayout.Width(180f));
            GUILayout.Label("Tipos:");
            _scrollLeft = GUILayout.BeginScrollView(_scrollLeft, GUILayout.Width(180f), GUILayout.Height(460f));
            if (OrderedTypes.Count == 0)
            {
                GUILayout.Label("(No tienes torres aún)");
            }
            else
            {
                foreach (TowerType type in OrderedTypes)
                {
                    int count = ByType[type].Count;
                    bool sel = _selected.HasValue && _selected.Value == type;
                    string label = (sel ? "▶ " : "   ") + DisplayName(type) + "  ×" + count;
                    GUI.color = sel ? Color.cyan : Color.white;
                    if (GUILayout.Button(label, GUILayout.Height(28f)))
                        _selected = type;
                    GUI.color = Color.white;
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // ---- Columna derecha: torres del tipo elegido ----
            GUILayout.BeginVertical();
            if (_selected.HasValue && ByType.TryGetValue(_selected.Value, out List<Tower> towers) && towers.Count > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(DisplayName(_selected.Value) + "  (" + towers.Count + ")");
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Subir todas " + (shift ? "+" + bulk : "+1"), GUILayout.Width(140f)))
                {
                    foreach (Tower t in towers) BuyCheapest(t, amount);
                }
                GUILayout.EndHorizontal();

                // Cabecera de columnas.
                GUILayout.BeginHorizontal();
                GUILayout.Label("#", GUILayout.Width(30f));
                GUILayout.Label("Nivel", GUILayout.Width(70f));
                GUILayout.Label("Mejoras (coste en oro)");
                GUILayout.EndHorizontal();

                _scrollRight = GUILayout.BeginScrollView(_scrollRight, GUILayout.Height(440f));
                for (int i = 0; i < towers.Count; i++)
                {
                    Tower t = towers[i];
                    if (t == null) continue;

                    GUILayout.BeginHorizontal("box");
                    GUILayout.Label((i + 1).ToString(), GUILayout.Width(28f));
                    GUILayout.Label("Lv " + t.level, GUILayout.Width(58f));

                    int gold = Gold();
                    DrawBuyButton("Vida", CostHealth(t), gold, () => Buy(t, 0, amount));
                    DrawBuyButton("Arm", CostArmor(t), gold, () => Buy(t, 1, amount));
                    DrawBuyButton("Esc", CostShield(t), gold, () => Buy(t, 2, amount));

                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Ver", GUILayout.Width(42f), GUILayout.Height(34f))) FocusCamera(t);
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
            }
            else
            {
                GUILayout.Label("Selecciona un tipo de torre a la izquierda.");
            }
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            // Permitir arrastrar la ventana por la barra de titulo.
            GUI.DragWindow(new Rect(0f, 0f, 100000f, 24f));
        }

        private static void DrawBuyButton(string label, int cost, int gold, Action onClick)
        {
            bool canAfford = gold >= cost;
            GUI.color = canAfford ? Color.white : new Color(1f, 0.5f, 0.5f);
            // label + coste; ancho fijo para que las filas queden alineadas.
            if (GUILayout.Button(label + "\n" + cost + "g", GUILayout.Width(66f), GUILayout.Height(34f)))
                onClick();
            GUI.color = Color.white;
        }

        private static string GoldLabel()
        {
            int g = Gold();
            return g == int.MaxValue ? "?" : g.ToString();
        }
    }

    // Evita el "clic fantasma": cuando el panel esta abierto y el raton esta encima,
    // se ignora el Update de UIManager (que es quien, al hacer clic izquierdo, lanza
    // un raycast para seleccionar/abrir la torre que haya debajo del cursor).
    [HarmonyPatch(typeof(UIManager), "Update")]
    internal static class UIManager_Update_Block
    {
        private static bool Prefix()
        {
            if (TowerManagerPanelPlugin.MenuOpen
                && TowerManagerPanelPlugin.CfgBlockClick != null
                && TowerManagerPanelPlugin.CfgBlockClick.Value
                && TowerManagerPanelPlugin.MouseOver())
            {
                return false; // saltar el Update original este frame
            }
            return true;
        }
    }
}
