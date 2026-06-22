# TowerManagerPanel

> Un mod de [BepInEx](https://github.com/BepInEx/BepInEx) para **Rogue Tower** que añade un **panel de gestión de torres**: ves todas tus torres agrupadas por tipo y subes el nivel de cualquiera desde un único sitio, sin tener que ir pinchando una por una por el mapa.

---

## Español

### ¿Qué hace?

Pulsa una tecla (**F1** por defecto) para abrir/cerrar un panel:

- **Columna izquierda:** un botón por cada **tipo** de torre que tienes (Ballesta, Fortaleza Helada, Rociador de Veneno, …) con cuántas tienes de cada uno (`×N`).
- **Columna derecha:** al seleccionar un tipo, la **lista vertical** de todas tus torres de ese tipo. De cada una ves su **nivel** y tienes botones para subirla:
  - **Vida / Arm / Esc** — sube ese nivel (Vida / Armadura / Escudo), igual que el panel de torre del juego, mostrando su **coste en oro**. Si no te llega el oro, el botón se ve en rojo y no hace nada.
  - **Ver** — centra la cámara sobre esa torre (en vista cenital) para localizarla.
- **Subir todas** — sube un nivel (la vía más barata) a **todas** las torres del tipo seleccionado de una tacada.
- **Mayús (Shift)** — mantenlo al pulsar cualquier botón de mejora (o "Subir todas") para subir de golpe varios niveles (10 por defecto, configurable).

No cambia ninguna mecánica: usa los **mismos métodos del juego** (`Tower.BuyHealthLevel/BuyArmorLevel/BuyShieldLevel`), que ya comprueban tu oro. Es solo una forma cómoda de mejorar muchas torres rápido.

> El panel se puede **arrastrar** por su barra de título. Mientras el ratón está encima del panel, se ignora el clic del juego para que no se te abra/seleccione una torre por detrás (configurable con `BlockClickThrough`).

### Instalación

1. Necesitas **[BepInEx 5.x](https://github.com/BepInEx/BepInEx/releases)** (x86 / 32-bit) instalado en Rogue Tower.
2. Descarga `TowerManagerPanel.dll` desde **[Releases](https://github.com/ROMPEFUEGOS/rogue-tower-tower-manager-panel/releases)** (si lo publicas) o cópialo desde tu build local.
3. Cópialo en `Rogue Tower/BepInEx/plugins/`.
4. Arranca el juego, entra en una partida y pulsa **F1**.

### Nota para Linux / Proton

Rogue Tower corre vía **Proton**. Para que BepInEx (y por tanto este mod) cargue, añade en Steam → clic derecho en el juego → Propiedades → *Opciones de lanzamiento*:

```
WINEDLLOVERRIDES="winhttp.dll=n,b" %command%
```

(o añade el override `winhttp = native,builtin` en el registro del prefijo de Proton).

### Configuración

Sección `[General]` de `BepInEx/config/com.fran.roguetower.towermanagerpanel.cfg` (se genera al primer arranque; recuerda **reiniciar** el juego tras editarla, BepInEx no recarga en caliente):

| Clave | Tipo | Por defecto | Descripción |
|---|---|---|---|
| `Enabled` | bool | `true` | Activa/desactiva el mod. |
| `ToggleKey` | KeyCode | `F1` | Tecla para abrir/cerrar el panel. |
| `BulkAmount` | int | `10` | Niveles que sube de golpe al mantener Mayús (Shift). |
| `BlockClickThrough` | bool | `true` | Ignora el clic del juego mientras el ratón está sobre el panel (evita seleccionar torres por detrás). |
| `UIScale` | float | `1` | Escala del panel. Súbelo (p.ej. `1.25`) si se ve pequeño. |

### ¿Cómo funciona? (interno)

- En `Update` lee la tecla de toggle y, mientras el panel está abierto, refresca cada ~0,5 s la lista de torres con `FindObjectsOfType<Tower>()`, agrupándolas por `Tower.towerType` y ordenándolas por posición (lista estable).
- El nivel y los costes se leen en vivo de cada `Tower` (`level`, `healthXP/armorXP/shieldXP`, `upgradeCostMultiplier`); el coste replica la fórmula del juego: `(10·nivel − ⌊xp⌋) · upgradeCostMultiplier`.
- La interfaz es IMGUI (`OnGUI` + `GUILayout.Window`). El oro se lee por reflexión (campo privado `ResourceManager.gold`) solo para colorear los botones; si fallara, el juego sigue siendo quien decide si hay oro.
- Un parche Harmony (`Prefix` de `UIManager.Update`) salta el `Update` original mientras el ratón está sobre el panel, para que el clic no haga *raycast* y abra/seleccione una torre por detrás.

### Compilar desde el código fuente

Requiere el **.NET SDK** y el `Assembly-CSharp.dll` **del propio juego** (no redistribuible).

```bash
# opcional si tu Rogue Tower no está en la ruta por defecto:
export ROGUE_TOWER_DIR="/ruta/a/steamapps/common/Rogue Tower"
./build.sh
```

Va contra `netstandard2.0` (Mono / Unity 32-bit).

---

## English

A [BepInEx](https://github.com/BepInEx/BepInEx) mod for **Rogue Tower** adding a **tower management panel**. Press **F1** to open a window: the left column lists each tower **type** you own (Ballista, Frost Keep, Poison Sprayer, …); selecting one shows a **vertical list of every tower of that type** with its **level** and upgrade buttons (Health / Armor / Shield, with gold cost), plus a **"Ver"** button to center the camera on it and a **"Subir todas"** button to level every tower of that type at once. Hold **Shift** to buy several levels per click (10 by default).

It changes no mechanics — it just calls the game's own `Tower.BuyHealthLevel/BuyArmorLevel/BuyShieldLevel` (which already check your gold). A Harmony prefix on `UIManager.Update` suppresses the game's click while the cursor is over the panel so you don't select towers behind it.

**Install:** needs BepInEx 5.x (x86). Drop `TowerManagerPanel.dll` into `Rogue Tower/BepInEx/plugins/`. On Linux/Proton add the Steam launch option `WINEDLLOVERRIDES="winhttp.dll=n,b" %command%`. Config: `BepInEx/config/com.fran.roguetower.towermanagerpanel.cfg`.

---

## Licencia / License

MIT — ver [LICENSE](LICENSE). Rogue Tower y sus assets son propiedad de sus respectivos dueños; esto es un mod no oficial hecho por fans. / Unofficial fan-made mod.
