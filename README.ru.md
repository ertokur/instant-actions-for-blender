[English](README.md) · **Русский**

# Instant Actions for Blender

Управляйте Blender с устройства Logitech, которое уже под рукой. Плагин для Logi Options+ выносит около 230 команд Blender
на **Actions Ring**, **MX Creative Keypad** и **MX Creative Dialpad**. Раскладка для моделирования готова сразу после
установки.

Работает в два шага. Сам плагин нажимает за вас стандартные сочетания клавиш Blender. Если поставить в Blender бесплатный
**аддон Instant Actions**, кнопки ещё и знают, что происходит в Blender.

| | Только плагин | Плагин + аддон Blender |
|---|---|---|
| Стандартные действия | стандартные сочетания, Blender на переднем плане | Python API Blender, в том числе в фоне |
| Действия без сочетания (добавить объект, движки, инструменты…) | – | ✓ |
| Текущий режим, инструмент и шейдинг на кнопке | – | ✓ |
| Недавние файлы, избранное, сохранённые виды, камеры, сцены, коллекции, рабочие пространства | – | ✓ |
| Ваши Python‑скрипты и любой оператор на кнопке | – | ✓ |
| Статус рендера, счётчик ошибок Python, тактильная отдача MX Master 4 | – | ✓ |

**[Скачать последнюю версию](https://github.com/ertokur/instant-actions-for-blender/releases/latest)** ·
[Сообщить о проблеме](https://github.com/ertokur/instant-actions-for-blender/issues)

## Требования
* **Blender 3.6 LTS или новее** (проверено на 3.6.23 и 5.3.1).
* **Logi Options+** с Logi Plugin Service 6.4 или новее.
* **Windows.** Поддержка macOS есть, но **на Mac не проверялась**. Там сочетания отправляются с `Ctrl`, как в раскладке
  Blender; часть из них занята самой macOS (`Ctrl+стрелки`, `Ctrl+Space`), а для видов с цифрового блока нужен numpad или
  *Emulate Numpad* в Blender. Действия через аддон от этих клавиш не зависят.

Сочетания — стандартные для вашей версии Blender (3.6, 4.0, 4.1+ и 5.0+ различаются). Если вы меняли раскладку Blender,
поставьте аддон.

## Как это работает

```
Мышь → Actions Ring (Options+) → Logi Plugin Service
                                    └─ «Instant Actions for Blender» (LogiPlugin/, C#)
                                          │ TCP 127.0.0.1, токен на сеанс
                                          ▼
                               Аддон Instant Actions (BlenderAddon/instant_actions/, Python)
                                          └─ выполняет действие в главном потоке Blender
```

1. **Аддон** слушает `127.0.0.1` (порт выбирает ОС, каждый запрос должен содержать случайный токен) и пишет
   discovery‑файл `%LOCALAPPDATA%\InstantActionsBlender\instances\<pid>.json`. Запросы читаются в фоновом потоке и
   выполняются в главном потоке Blender через `bpy.app.timers` (bpy не потокобезопасен).
   Blender из Microsoft Store — пакет MSIX: Windows кладёт его файл в
   `%LOCALAPPDATA%\Packages\BlenderFoundation.Blender_…\LocalCache\Local\InstantActionsBlender\instances`, и плагин
   Logi ищет и там.
2. **Плагин Logi** находит запущенные Blender по этим файлам и отправляет нажатие на кольце в Blender на переднем плане
   (или в последний использованный). Без аддона он отправляет стандартное сочетание клавиш запущенной версии Blender
   (версия читается из `blender.exe`).

Меню, круговые меню и модальные инструменты (меню Add, круговое меню шейдинга, Move, Extrude, Knife…) запускаются
своим сочетанием клавиш, когда Blender на переднем плане, — тогда они открываются у курсора; иначе — через аддон.

### Нагрузка на систему
* Blender: один фоновый поток ждёт подключений; обработчик главного потока — таймер, который при отсутствии запросов
  только заглядывает в пустую очередь. Никаких обработчиков depsgraph и перерисовки.
* Плагин Logi: пока Blender не запущен, раз в 3 с читает список папок `instances` и не обращается к сети. Пока запущен —
  небольшой запрос `status` примерно 3 раза в секунду, когда Blender на переднем плане, и раз в секунду в фоне.

## Установка
Файлы — в [последнем релизе](https://github.com/ertokur/instant-actions-for-blender/releases/latest).

### 1. Плагин Logi
Дважды щёлкните `InstantActionsBlender_1.0.0.lplug4`. Если Options+ оставит плагин отключённым, потому что он не из
магазина, разрешите его в **Customize Ring → All Actions**.

### 2. Аддон Blender (необязательно, но рекомендуется)
* **Blender 4.2 и новее:** Edit → Preferences → Get Extensions → ⌄ → **Install from Disk…** →
  `instant_actions-1.0.0.zip`.
* **Blender 3.6 – 4.1:** Edit → Preferences → Add-ons → **Install…** → `instant_actions-1.0.0-legacy.zip`, затем включите
  «Instant Actions».

В настройках аддона показаны состояние подключения, папка скриптов и кнопка «Restart Connection».

### 3. Настройка кольца
1. Options+ → ваша мышь → **Actions Ring**.
2. Вверху выберите пресет **Instant Actions For Blender** (он предлагается для Blender). Кольцо по умолчанию собрано для
   моделирования: Object/Edit, круговое меню шейдинга, Frame Selected, Save и четыре вложенные папки по 8 действий:
   *Select* (выделение вершин/рёбер/граней, Select All, Invert, Select Linked, Hide, Reveal), *Modeling* (Extrude, Inset,
   Bevel, Loop Cut, Knife, Merge, Dissolve, Fill), *Object* (Move, Rotate, Scale, Duplicate, Join, меню Apply,
   круговое меню Snap, Delete) и *View* (Front, Right, Top, Perspective/Ortho, Camera, Frame All, Local View, X-Ray).
   Всё это работает и без аддона. У каждой папки свой значок нейтрального серого цвета, заметный и на светлом, и на
   тёмном кольце.
3. **All Actions → Installed Plugins → Instant Actions for Blender** → перетащите действия на кольцо.

Options+ применяет пресет только при создании профиля. Если кольцо для Blender у вас уже есть, новая раскладка появится
после удаления этого профиля в Options+ (ваши изменения в нём пропадут).

### MX Creative Keypad и Dialpad
* **Keypad** — пять страниц по 9 кнопок: *Modeling* (Object/Edit, вершины/рёбра/грани, Extrude, Inset, Bevel, Loop Cut,
  Knife), *Mesh* (Merge, Dissolve, Fill, Separate, Recalculate Normals, выделение), *Object* (Move, Rotate, Scale,
  Duplicate, Delete, Join, Set Parent, меню Apply, круговое меню Snap), *View* и *Project* (папки Recent Files,
  Favorites, Saved Views, Add to Favorites, Save, круговое меню шейдинга, Render Status, Python Errors, Undo).
* **Dialpad** — на кнопках Object/Edit, круговое меню шейдинга, Frame Selected и Save; колёсики — на страницах по два:
  *View* (Orbit, Zoom), *Edit* (Undo/Redo, Select Mode), *Tools* (Transform Tool, Proportional Size) и
  *Look* (Viewport Shading, View Angle).

### Колёсики
Действия *Blender Dial* для колёсиков и роликов: Undo/Redo, Frame, Keyframes, Zoom, Orbit, Orbit Up/Down, Roll, Transform
Tool, Select Mode, Viewport Shading и View Angle (работают и через стандартные сочетания), а также Proportional Size,
Viewport Lens и Saved Views, которым нужен аддон. Рядом с колёсиком показывается текущее значение, если Blender его
сообщает.

### Списки на кольце
Папки плагина Options+ предлагает только для устройств с кнопками (Keypad), но не для Actions Ring. Для кольца есть
действия *Blender List*, которые показывают те же списки нумерованными кнопками — *Recent File 1–8*, *Favorite 1–8*,
*View 1–8* и *Save View*, *Camera 1–8*, *Workspace 1–8* — с настоящими именами. Положите их в папку кольца, и получится список.

## Стандартные действия
Плагин использует язык Options+: английский, немецкий, испанский, французский, португальский, русский, корейский,
упрощённый китайский и японский. Термины Blender взяты из официальных переводов Blender.

Около 230 действий в 11 группах, например: **File** (Save, Save As, Save Incremental, Open, Open Recent, New, импорт/экспорт FBX,
glTF и OBJ, Append), **Edit** (Undo, Redo, Undo History, Repeat Last, Adjust Last Operation, Search, Quick Favorites,
Rename), **Modes** (Object/Edit, круговое меню режимов, Object/Edit/Sculpt/Weight Paint/Texture Paint, выделение
вершин/рёбер/граней), **Objects** (выделить всё/снять/инвертировать, инструмент Select Box, Duplicate, Duplicate Linked,
Delete, скрыть/показать, Join, родитель, Move to Collection, меню Apply и Add, Shade Smooth/Flat, Origin to Geometry,
добавить куб/камеру/свет), **Transform & Snapping** (Move, Rotate, Scale, сброс трансформаций, инструменты
Move/Rotate/Scale/Transform, всплывающая панель инструментов, привязка, пропорциональное редактирование, круговые меню
центра и ориентации), **View** (Front/Back/Right/Left/Top/Bottom, Perspective/Ortho, камера, Frame Selected/All,
Local View, круговое меню вида, Walk/Fly, развернуть область / на весь экран, Toolbar, Sidebar, Gizmos, Overlays, X-Ray),
**Shading** (круговое меню, переключение каркаса, Wireframe/Solid/Material/Rendered), **Mesh Editing** (Extrude, Inset,
Bevel, Loop Cut, Knife, Fill, Merge, Separate, Split, Rip, Dissolve, Recalculate Normals, Select Linked, Subdivide),
**Animation** (Play/Pause, воспроизведение назад, начало/конец, шаг по кадрам и ключам, Insert Keyframe, меню ключей,
Delete Keyframe, Auto Keying), **Render** (рендер кадра/анимации, окно рендера, отмена, рендер вьюпорта,
EEVEE/Cycles/Workbench) и **Windows** (рабочие пространства, Preferences, 3D Viewport/Node Editor/Outliner/Properties/
Python Console/Text Editor/Dope Sheet, системная консоль, скриншот, перезагрузка скриптов).

Сочетания по умолчанию взяты из стандартных раскладок Blender 3.6 – 5.3; плагин выбирает их по версии запущенного
Blender (например, Insert Keyframe до 4.1 — `I` с меню, с 4.1 — `I` сразу и `K` для меню, а стрелки следующего/
предыдущего ключа в 5.0 поменялись местами). У каждого действия своя иконка ([Tabler Icons](https://tabler.io/icons), MIT);
Options+ раскрашивает иконки под свою светлую или тёмную тему, плагин добавляет только цвета состояний.

Ещё: выделение (Select Grouped/Linked/More/Less, родитель/потомок), Make Links, Link to Collection, Mirror, уровни
Subdivision 1–3, Transfer Mode, Affect Only Origins, привязка 3D-курсора, круговое меню спада пропорционального
редактирования, меню меша (Edge, Face, Vertex, Split, Normals, Extrude, Select Similar, UV Unwrap), Vertex Slide,
Edge Crease, Shrink/Fatten, To Sphere, Shear, Bend, Triangulate, Tris to Quads, Offset Edge Loops, Vertex Bevel,
Merge by Distance, швы и острые рёбра, Flip Normals, Bridge Edge Loops, вращение/наклон/сдвиг вида с цифровой
клавиатуры и масштаб, области масштаба/отсечения/рендера, Quad View, меню Keying Set, диапазон предпросмотра,
начальный/конечный кадр, маркеры, Play Rendered Animation, другие редакторы, Batch Rename, Revert и Quit.

Действия, у которых нет сочетания клавиш ни в одной версии Blender, вынесены в отдельные группы «(Blender add-on)».
Если нажатое действие не может выполниться (нет аддона и нет сочетания или оно недоступно в текущем режиме),
появляется уведомление Windows. Там, где та же клавиша в другом режиме делает другое (`Ctrl+B` — Bevel в Edit Mode),
действие сначала выполняется через аддон.

С аддоном:
* **Живое состояние на кнопках** — режим, режим выделения, активный инструмент, привязка, пропорциональное
  редактирование, перспектива/орто, вид из камеры и локальный вид, toolbar/sidebar/gizmos/overlays/X-Ray, тип шейдинга,
  движок рендера, Auto Keying (красным) и воспроизведение (Play превращается в Pause).
* **Тактильная отдача (MX Master 4)** — рендер готов, рендер отменён, запекание готово, файл сохранён, действие с
  кольца не удалось выполнить. Вид отклика меняется в Logi Options+. (У Python API Blender нет доступа к журналу Info,
  поэтому события «ошибка в журнале Info» нет.)
* **Папки** — **Scenes** (переключение), **Collections** (показать/скрыть во вьюпорте), **Cameras** (сделать активной и
  смотреть через неё), **Workspaces** (переключение), **Recent Files** (собственный список Blender), **Favorites** (файлы,
  добавленные действием *Add to Favorites*; список хранится в `%LOCALAPPDATA%\InstantActionsBlender\favorites.json`) и
  **Saved Views** (положения вьюпорта, сохранённые в .blend‑файле, с кнопкой *Save View*). Активный элемент подсвечен.
  Если есть несохранённые изменения, Blender спросит, прежде чем открыть другой файл.
* **Python Errors** — считает ошибки Python (traceback) в Blender и показывает их число значком; нажатие открывает
  системную консоль (Windows) и Info‑лог и сбрасывает счётчик.
* **Render Status** — показывает, идёт ли рендер, закончился он или упал; нажатие запускает рендер кадра, а во время
  рендера показывает его окно. Без аддона отправляется F12.
* **Отмена** — действия через аддон создают шаг отмены: `Ctrl+Z` их отменяет, а Blender спросит о сохранении при выходе.
* **Цвета состояний** — зелёный для «включено» и «готово», оранжевый — «идёт», красный — ошибки и Auto Keying, плюс
  точка под значком, чтобы состояние не зависело только от цвета. Контраст цветов не ниже 3:1 и на светлом, и на
  тёмном кольце.
* **Script** — каждый `.py`‑файл папки скриптов (настройки аддона; по умолчанию
  `<пользовательские скрипты Blender>\instant_actions_scripts`, файлы на `_` пропускаются) и каждый текстовый блок с
  именем на `.py` становятся действиями.
* **Blender Operator** — любой оператор по idname с необязательными свойствами, например `mesh.primitive_cube_add` и
  `size=2, location=(0, 0, 1)` (в Blender: правый клик по кнопке → Copy Python Command). Свойства принимают только
  литералы, ничего не выполняется как код.

## Сборка из исходников
Нужны .NET 10 SDK, Logi Options+ и `logiplugintool` (`dotnet tool install --global LogiPluginTool`).

```powershell
# Плагин Logi. Сборка Debug подключается к Logi Plugin Service без упаковки.
cd LogiPlugin\src
dotnet build -c Release
logiplugintool pack ..\bin\Release ..\InstantActionsBlender_1.0.0.lplug4
cd ..\..

# Аддон Blender: extension (4.2+) и обычный аддон (3.6 - 4.1)
blender --command extension build --source-dir BlenderAddon\instant_actions --output-dir .
Compress-Archive -Path BlenderAddon\instant_actions -DestinationPath instant_actions-1.0.0-legacy.zip
```

## Отладка
* Журнал плагина Logi: `%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\InstantActionsBlender.log`.
* Blender пишет строки `Instant Actions: …` в системную консоль (Window → Toggle System Console).

## Безопасность
Аддон слушает только `127.0.0.1`; каждый запрос должен содержать токен из discovery‑файла в профиле пользователя.
Скрипты запускаются только из вашей папки скриптов и из текстовых блоков открытого файла.
Проект не собирает данных и никуда не подключается за пределами вашего компьютера.

## Структура репозитория
```
LogiPlugin/                     плагин Logi Options+ (Logi Actions SDK, C#, .NET 10), MIT
BlenderAddon/instant_actions/   аддон / extension Blender (Python, Blender 3.6+), GPL-3.0-or-later
```

## Лицензия
* Плагин Logi: [MIT](LICENSE).
* Аддон Blender: [GPL-3.0-or-later](BlenderAddon/instant_actions/LICENSE), потому что использует GPL‑API Python Blender. Это
  отдельная программа, в пакет плагина она не входит.
* Иконки: [Tabler Icons](https://tabler.io/icons), [MIT](LogiPlugin/src/Icons/LICENSE-tabler-icons.txt).

## Товарные знаки
Blender и логотип Blender — товарные знаки Blender Foundation; логотип в иконке плагина не изменён и только показывает,
с какой программой работает плагин. Logitech, Logi, MX, Options+ и Actions Ring — товарные знаки Logitech. Это
независимый проект, не связанный с ними и не одобренный ими.
