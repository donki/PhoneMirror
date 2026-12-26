# Changelog — sOC Phone Mirror

## 2026.12.26.0 — Acceso web / Web access

**Español**

- **El móvil, desde el navegador de otro equipo de tu red.** Botón nuevo del globo: enciende el acceso
  web y da la dirección para ver la pantalla y manejarla (tocar, deslizar, rueda, teclado, escribir
  texto con acentos, atrás, inicio, recientes, notificaciones, girar y volumen) desde otro PC, una
  tablet o un móvil. Muestra el móvil de esa ventana, que puede estar minimizada.
- **Apagado de fábrica**, con usuario y contraseña ya puestos y que se pueden cambiar. La contraseña es
  distinta en cada equipo. La conexión va cifrada (HTTPS), solo se atiende a la red local y cinco
  fallos seguidos bloquean esa dirección un minuto.
- **Salir justo al abrir** ya no deja la aplicación buscando móviles con la ventana cerrada.
- 56 pruebas nuevas (`WebAccessTests` y una más en `CuelguesTests`).

**English**

- **The phone, from a browser on another device on your network.** New globe button: it turns on web
  access and gives you the address to see the screen and control it (tap, swipe, wheel, keyboard, text
  with accents, back, home, recents, notifications, rotate and volume) from another PC, a tablet or a
  phone. It shows the phone of that window, which can be minimized.
- **Off by default**, with a user and password already set, which you can change. The password is
  different on each PC. The connection is encrypted (HTTPS), only the local network is served and five
  failures in a row lock that address out for a minute.
- **Quitting right after opening** no longer leaves the app looking for phones with its window closed.
- 56 new tests (`WebAccessTests` and one more in `CuelguesTests`).

## 2026.12.7.0 — Menú de los cuadros de texto / Text-box menu

**Español**

- **Botón derecho en los cuadros de texto** (la dirección del móvil por Wi-Fi, el código de
  emparejamiento…): Cortar, Copiar, Pegar y Seleccionar todo, con sus iconos, en el idioma de la
  aplicación y con el aspecto de los demás menús, en claro y en oscuro, en vez del menú gris de Windows.

**English**

- **Right-click on text boxes** (the phone's Wi-Fi address, the pairing code…): Cut, Copy, Paste and
  Select all, with their icons, in the app's language and with the look of the other menus, in light
  and dark, instead of the grey Windows menu.

## 2026.12.6.0 — Sin cuelgues ni adb huérfanos / No hangs or orphaned adb

**Español**

- **adb ya no puede dejar la aplicación esperando para siempre.** Cada orden tiene un tiempo
  máximo (30 s; 15 min para copiar o instalar) y, si se pasa o se cancela, el adb que se ha quedado
  colgado se cierra.
- **No se lanzan adb unos encima de otros.** Con adb lento (arrancando su servidor o con el PC sin
  memoria) la búsqueda de móviles cada tres segundos apilaba un adb tras otro; ahora espera a la
  búsqueda que ya está en marcha. Y mientras el servidor de adb no contesta, las órdenes van de una
  en una: dos que lo arrancan a la vez se pelean por el puerto y el que pierde se cierra de golpe
  (un fallo que la Store apuntaba a la aplicación).
- **«Conectando…» ya no se queda para siempre.** Si el móvil acepta la conexión pero no manda la
  pantalla, a los 30 s se dice y se puede volver a conectar.
- **El vídeo no espera a la ventana.** Cada cuadro se deja listo y la ventana pinta el último que
  haya; antes el hilo del vídeo se quedaba esperando a que la ventana pintara.
- **«Salir» cierra antes la sesión** (el servidor del móvil, su adb y el puerto redirigido) y
  después la aplicación, sin esperar más de 5 s.
- Un error al arrancar se dice y la aplicación se cierra, en vez de quedarse un proceso sin ventana.
- Las carpetas de red del PATH no se miran al buscar adb (un servidor apagado dejaba la ventana sin
  contestar), avisar a Windows del cambio del PATH no espera a ventanas colgadas de otros programas,
  y un portapapeles del móvil con un tamaño imposible cierra el canal en vez de tumbar la aplicación.
- 17 pruebas nuevas (`CuelguesTests`).

**English**

- **adb can no longer leave the app waiting forever.** Every command has a time limit (30 s;
  15 min to copy or install) and a stuck adb is closed when it runs out or is cancelled.
- **No more adb piled on top of each other.** With a slow adb (starting its server, or the PC out of
  memory) the phone search every three seconds stacked one adb after another; now it waits for the
  search already running. While the adb server is not answering, commands go one at a time: two
  starting it at once fight for the port and the loser aborts (a failure the Store blamed on the app).
- **"Connecting…" no longer lasts forever.** If the phone accepts the connection but never sends the
  screen, after 30 s it says so and you can connect again.
- **Video does not wait for the window.** Each frame is left ready and the window paints the latest
  one; before, the video thread waited for the window to paint.
- **"Quit" closes the session first** (the server on the phone, its adb and the forwarded port) and
  then the app, waiting no more than 5 s.
- A startup error is shown and the app exits, instead of leaving a process without a window.
- Network folders in PATH are skipped when looking for adb, telling Windows about the PATH change
  does not wait for other programs' hung windows, and an impossible clipboard size from the phone
  closes the channel instead of bringing the app down.
- 17 new tests (`CuelguesTests`).

## Sin versión nueva (2026-12-06) — Cobertura con la medida común / Coverage with the shared measure

**Español**

- Solo pruebas: la cobertura de toda la app se mide con el script común `Mobile/Shared/cobertura-app.py`
  (General §8.6: solo código ejecutable) desde `tools/cobertura.ps1`; se borra el propio
  `tools/cobertura-app.py`. **92,2 %** (2212 de 2399 líneas ejecutables); baja del 93,3 % por el
  cambio de medida y el código nuevo, no por pruebas quitadas.

**English**

- Tests only: whole-app coverage uses the shared script `Mobile/Shared/cobertura-app.py` (General
  §8.6: executable code only) through `tools/cobertura.ps1`; the old `tools/cobertura-app.py` is
  removed. **92.2 %** (2,212 of 2,399 executable lines), down from 93.3 % because of the new measure.

## 2026.10.16.0 — Menú de la bandeja como en el resto de apps sOC / Tray menu like the other sOC apps

**Español**

- El menú del icono junto al reloj tiene el mismo aspecto que en el resto de aplicaciones sOC, con
  iconos, en tema claro y oscuro.

**English**

- The menu of the icon next to the clock looks the same as in the other sOC apps, with icons, in
  light and dark theme.

## 2026.10.3.0 — Pruebas de las ventanas y dos arreglos / Window tests and two fixes

**Español**

- **Ya no se abren dos sesiones con el mismo móvil.** Si el temporizador que busca móviles y un
  clic (o el cambio de móvil) llegaban a la vez mientras la primera conexión aún arrancaba, salían
  dos sesiones contra el mismo móvil. Ahora solo se conecta una vez.
- **Al tocar con el ratón, el móvil recibe primero el «dedo abajo».** Capturar el ratón dispara un
  movimiento y llegaba antes que el toque; ahora se manda el toque y después se captura.
- Una ventana cerrada deja de buscar móviles (antes su temporizador seguía).
- El banco de pruebas prueba ahora también las ventanas, la sesión de espejo (con un servidor de
  réplica de mentira) y el descodificador H.264 de Windows con un vídeo hecho a mano:
  **223 pruebas** y **93,3 %** de cobertura sobre toda la aplicación (antes 178 y 34,6 % con la
  misma medida). Lo que la ventana pide al sistema (adb, bandeja, portapapeles, diálogos) pasa por
  una pieza que en las pruebas se cambia por un doble.

**English**

- **No more two sessions with the same phone.** If the phone-polling timer and a click (or picking
  another phone) arrived together while the first connection was still starting, two sessions were
  opened. Now it connects only once.
- **When you touch with the mouse, the phone gets the "finger down" first.** Capturing the mouse
  fires a move that arrived before the touch; now the touch goes first and then the mouse is
  captured.
- A closed window stops looking for phones (its timer used to keep running).
- The test suite now also covers the windows, the mirror session (against a fake mirroring server)
  and the Windows H.264 decoder with a hand-made video: **223 tests** and **93.3 %** line coverage
  of the whole app (was 178 and 34.6 % measured the same way).

## 2026.9.29.0 — Textos sin nombres de productos ajenos

- El aviso de ficheros del paquete puestos al día dice «adb y el servidor de réplica de pantalla»
  en vez del nombre del fichero del servidor, y lo mismo los mensajes de error cuando ese servidor
  falta, se para o no contesta. La nota de licencias (Apache 2.0) sigue nombrándolo, como exige.

## 2026.9.26.0 — Instalada desde la Store, adb funciona y la aplicación no se cierra

- La Store la rechazó (10.1.2.10, «se cierra tras arrancar», Surface Laptop 4). Instalada desde el
  MSIX, la carpeta del paquete es de solo lectura y la aplicación copiaba adb a
  `%LOCALAPPDATA%\sOCPhoneMirror\Assets`. Dentro de un paquete esa carpeta está virtualizada, y
  cuando adb se relanza a sí mismo para arrancar su servidor lo hace por la ruta real, que no existe:
  «CreateProcessW failed … (3)», «cannot connect to daemon», y adb no llegaba a funcionar nunca.
  Ahora, dentro del paquete, se usa directamente la carpeta `Assets` que trae el MSIX y no se copia
  nada. La versión portable sigue igual.
- Un error que no se esperaba ya no cierra la aplicación: se apunta en el registro y se avisa en la
  barra de estado («Algo ha fallado, pero la aplicación sigue abierta…»).

## 2026.9.21.0 — MSIX aceptable por la Store: adb como alias de la aplicación principal

- Partner Center rechazaba el paquete: el alias `adb.exe` iba como una segunda aplicación sin
  entrada en Inicio (`AppListEntry="none"`), que la Store considera «aplicación desatendida» y
  exige un permiso especial (HeadlessAppBypass). Ahora el alias de ejecución cuelga de la
  aplicación principal: mismo `adb` en el PATH, sin segunda aplicación. Sin cambios en el exe.

## 2026.9.19.0 — Aviso de la bandeja sin el «(^)»

- El globo que sale al esconderse en el área de iconos decía «(^)»; ya no.

## 2026.9.18.0 — El exe se basta solo: adb y scrcpy-server van dentro

- **adb, sus DLL y scrcpy-server van dentro del ejecutable.** Al arrancar, si no existe la carpeta
  `Assets` junto al exe, o le falta algo, o lo que hay es de otra versión (tamaño o SHA-256
  distintos), la crea y copia o actualiza los ficheros. Si ahí no se puede escribir (instalado desde
  el MSIX o en Archivos de programa) los deja en `%LOCALAPPDATA%\sOCPhoneMirror\Assets`. Ya no hace
  falta copiar `Assets` a mano junto al exe: basta con el exe.

## 2026.9.17.1 — Corregido el selector de instancias

- «Ventana nueva» no abría nada: al cerrarse el diálogo, Windows daba la aplicación por terminada
  antes de abrir la ventana. Y la lista identifica cada ventana con el modelo y el número de serie
  del móvil elegido (o «sin móvil»), también antes de conectar.

## 2026.9.17.0 — Si ya hay una abierta, pregunta; globo al esconderse; scrcpy-server suelto

- **Al arrancar con otra Phone Mirror abierta** (a la vista o en la bandeja) pregunta: enseñar una
  de las que hay (lista, con el móvil de cada una en el título) o abrir una ventana nueva. Con
  `--tray`, `--connect`, `--serial` o `--new` no pregunta.
- La primera vez que se esconde en la bandeja sale un **globo** desde el icono: Windows 11 mete los
  iconos nuevos en el desbordamiento (^) y parecía que la aplicación se había cerrado. El menú del
  icono sigue con Abrir y Salir.
- El título de la ventana lleva el móvil conectado.
- Corregido: con el exe único, `scrcpy-server` se metía dentro del exe y no quedaba en `Assets`;
  ahora va suelto junto al exe (como adb).

## 2026.9.16.1 — adb va dentro del paquete

- **adb, sus dos DLL y su NOTICE van dentro** (`Assets\platform-tools`, platform-tools r37.0.1,
  Apache 2.0: la cláusula 3.6 de la licencia del SDK remite los componentes de código abierto a su
  propia licencia, como hace scrcpy). Ya no hace falta tener nada instalado ni descargar nada: la
  descarga y «buscar adb.exe» quedan de respaldo.
- **adb en el PATH**: la versión portable añade `Assets\platform-tools` al PATH del usuario al
  arrancar (si no hay ya otro adb en el PATH) y avisa a Windows; el MSIX declara `adb` como alias
  de ejecución, que es como la Store pone ejecutables en el PATH.

## 2026.9.16.0 — adb se encuentra, se descarga o se señala; aviso de Xiaomi

- **Sin adb no se queda parada**: si no lo encuentra, el aviso trae dos botones, descargar las
  platform-tools de Google (7 MB) o **buscar adb.exe** en el PC (la ruta se recuerda). Además busca
  en muchos más sitios: raíz de las unidades, Descargas, Escritorio, Documentos, `C:\Android`,
  `Program Files\Android`, carpetas `platform-tools` y `scrcpy` sueltas… La Microsoft Store
  rechazó el envío del 15-09 porque «adb.exe no se encontraba aunque las platform-tools estaban
  instaladas» (10.1.2.10): estaban fuera del PATH.
- **Aviso de la depuración USB**: sin móvil o sin autorizar, la ventana recuerda cómo activar la
  depuración USB y que en Xiaomi, Redmi y POCO hace falta también «Depuración USB (ajustes de
  seguridad)», que es lo que deja al ratón y al teclado del PC manejar el móvil.
- Ficha de la Store: la dependencia de las platform-tools va en las dos primeras líneas de la
  descripción, como pide la política 10.2.4.1.

## 2026.9.15.0 — Siempre en la bandeja

- La aplicación vive en la bandeja del sistema: el icono está siempre, y cerrar o minimizar la
  ventana la esconde en vez de salir (se sale con «Salir» en el menú del icono, o se vuelve a abrir
  con un clic). El interruptor «abrir al conectar» ya solo decide si el móvil que se enchufa abre
  la ventana escondida y si la aplicación arranca con Windows.

## 2026.9.14.1 — Se conecta sola al abrir

- Al abrir la aplicación con un móvil enchufado (o al enchufarlo con la ventana abierta y sin
  sesión) se conecta sola, sin pulsar nada. Si pulsas Desconectar, no vuelve a conectarse con ese
  móvil hasta que lo desenchufes y lo vuelvas a enchufar.

## 2026.9.14.0 — adb se instala solo y la ventana se abre al enchufar el móvil

- **Sin adb, se descarga**: si en el equipo no hay platform-tools, la aplicación las baja de Google
  (`dl.google.com`, unos 8 MB) al primer arranque y deja `adb.exe` en
  `%LOCALAPPDATA%\sOCPhoneMirror\platform-tools`. No se redistribuye nada: la licencia del SDK de
  Android no lo permite, y por eso no va en el paquete ni en un zip propio.
- **Abrir al conectar un móvil** (botón 📱 en la barra, como Vysor): la aplicación arranca con
  Windows escondida en la bandeja y, en cuanto adb ve un móvil (por USB o por Wi-Fi), enseña la
  ventana y lo espeja. Al desenchufarlo vuelve a la bandeja; cerrar la ventana la esconde, y
  «Salir» está en el menú del icono. El ajuste es la propia entrada de arranque de Windows.

## 2026.9.13.2 — Conectar por Wi-Fi

- Botón **Wi-Fi** junto al de buscar móviles: pide la dirección del móvil (IP o IP:puerto) y lo
  conecta por red con adb, sin abrir una consola. Para la «Depuración inalámbrica» de Android 11+,
  la misma ventana hace la vinculación con el código de seis cifras.
- Las direcciones que han funcionado se recuerdan y se vuelven a conectar al arrancar: el móvil que
  esté encendido y en la misma red aparece en la lista solo.

## 2026.9.13.1 — Botón de silencio

- Botón de **silenciar** junto a los de volumen: manda la tecla de silencio del móvil (alterna
  silencio / sonido). Es el sonido del teléfono lo que se silencia; esta ventana no reproduce audio.

## 2026.9.11.1 — Primera versión

- Espejo del móvil conectado por USB en una ventana de Windows: `scrcpy-server` en el móvil,
  H.264 descodificado con Media Foundation (sin FFmpeg ni ninguna dependencia LGPL) y pintado en un
  `WriteableBitmap`.
- Ratón: clic y arrastrar tocan; botón derecho, atrás; central, inicio; rueda, desplazar
  (con Mayús, horizontal).
- Teclado: las letras y signos van como texto; flechas, Intro, Retroceso, Supr, Esc, Tab, Inicio,
  Fin, AvPág, RePág y las teclas de volumen y multimedia, como teclas. Ctrl+V pega el portapapeles
  del PC en el móvil; Ctrl+C trae el del móvil.
- Barra de botones: atrás, inicio, recientes, notificaciones, apagar/encender pantalla, girar,
  volumen, captura (a `Imágenes\Phone Mirror`), copiar/pegar portapapeles, siempre encima, idioma.
- Arrastrar un APK lo instala; cualquier otro fichero se copia a `Download` del móvil.
- La ventana se adapta al formato del móvil: al girar (un juego apaisado) pasa a apaisada y al
  volver, a vertical, conservando el tamaño y sin salirse de la pantalla.
- «Acerca de» con la estructura canónica del catálogo (contacto, idioma, privacidad, licencia,
  aviso legal).
- `--connect` y `--serial <serie>` para arrancar ya conectado; una ventana por móvil.
- Detecta los móviles cada tres segundos hasta que hay sesión; español e inglés; tema claro y
  oscuro siguiendo a Windows.
