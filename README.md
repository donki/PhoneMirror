# sOC Phone Mirror

Ver y manejar el móvil Android conectado por cable desde una ventana de Windows.

- **Qué hace.** Enseña la pantalla del móvil en el PC y deja tocarla con el ratón y escribir con el
  teclado. Botones de atrás, inicio, recientes, notificaciones, pantalla, giro y volumen; captura de
  pantalla; portapapeles en los dos sentidos; arrastrar un APK lo instala y cualquier otro fichero
  se copia a `Download`.
- **Cómo funciona.** Empuja `scrcpy-server` (Apache 2.0) al móvil por adb y lo lanza; el servidor
  codifica la pantalla en H.264 y lo manda por un socket, y recibe los toques por otro. El cliente
  descodifica con el MFT H.264 de **Media Foundation**, que trae Windows: no hay FFmpeg ni ninguna
  dependencia LGPL (constitución, sección 4). El protocolo es el de scrcpy 4.1 y está documentado en
  `Services/ScrcpySession.cs` y `Services/ControlChannel.cs`.

## Dónde conseguirla

- **Microsoft Store:** https://apps.microsoft.com/detail/9N0S24Z4DLS1
- **Releases de GitHub** (APK / EXE / MSIX de cada versión): https://github.com/donki/PhoneMirror/releases

## Ejecutar

```
dotnet run --project PhoneMirror.csproj
```

Hace falta:

- **adb.exe** (Android platform-tools, de Google) y **scrcpy-server** **van dentro del ejecutable**
  (Apache 2.0; ver `THIRD-PARTY-NOTICES.md`). Al arrancar, si no existe la carpeta `Assets` junto al
  exe, o le falta algo, o lo que hay es de otra versión (tamaño o SHA-256 distintos), la crea y copia
  o actualiza los ficheros; si ahí no se puede escribir (MSIX, Archivos de programa) los deja en
  `%LOCALAPPDATA%\sOCPhoneMirror\Assets`. Basta con el exe suelto. La versión portable añade la
  carpeta de adb al PATH del usuario si no hay otro adb; el MSIX expone `adb` como alias de ejecución.
  Si faltara, se busca en la ruta elegida con «Buscar adb.exe…», la variable `ADB`, `ANDROID_HOME` / `ANDROID_SDK_ROOT`,
  los SDK habituales (`Program Files\Android`, `%LOCALAPPDATA%\Android\Sdk`, `C:\Android`…), el
  `PATH` y carpetas `platform-tools` sueltas (raíz de las unidades, Descargas, Escritorio,
  Documentos). Si no está, se descarga de `dl.google.com` a `%LOCALAPPDATA%\sOCPhoneMirror`.
- El móvil por USB con **depuración USB** activada y el PC aceptado en el móvil. En **Xiaomi, Redmi
  y POCO** (HyperOS/MIUI) hay que activar además **«Depuración USB (ajustes de seguridad)»** en las
  opciones de desarrollador: sin eso la pantalla se ve pero el ratón y el teclado no la controlan.
- `Assets\scrcpy-server` en el repositorio (`tools\get-scrcpy-server.ps1` lo vuelve a bajar y
  comprueba el SHA-256); al compilar se embebe en el exe.

Opciones: `--connect` conecta solo con el primer móvil listo; `--serial <serie>` conecta con ese
móvil (una ventana por móvil: se puede abrir una para el teléfono y otra para la tablet).

## Manejo

| Gesto | Qué hace |
|---|---|
| Clic y arrastrar | Tocar y deslizar |
| Botón derecho | Atrás (o encender la pantalla si está apagada) |
| Botón central | Inicio |
| Rueda / Mayús+rueda | Desplazar vertical / horizontal |
| Teclear | Escribe en el móvil (letras como texto; flechas, Intro, Retroceso… como teclas) |
| Ctrl+V | Pega el portapapeles del PC en el móvil |
| Ctrl+C | Copia lo seleccionado en el móvil y lo trae al PC |
| Arrastrar un `.apk` | Lo instala |
| Arrastrar otro fichero | Lo copia a `/sdcard/Download` |

## Acceso web

El botón del globo enciende un servidor HTTPS propio (`Services/WebMirrorServer.cs`, sobre `SslStream`:
ni ASP.NET ni permisos de administrador) que enseña y maneja desde un navegador el móvil de esa ventana.

- **Apagado de fábrica.** Usuario `phone` y una contraseña de 12 caracteres que se genera en cada equipo
  la primera vez (no una fija: el código es público). Se ven y se cambian en la misma ventana; se guardan
  en `%LOCALAPPDATA%\sOCPhoneMirror\web.json`, con la contraseña cifrada con DPAPI.
- Puerto 8443; si está ocupado (otra ventana), los siguientes. Certificado propio (`web.pfx`): el
  navegador avisa la primera vez. El Firewall de Windows puede preguntar al encenderlo.
- Solo contesta a direcciones privadas; cinco fallos bloquean esa dirección un minuto; la sesión dura
  12 horas y se pierde al apagar el acceso, al guardar los ajustes o al cerrar la aplicación.
- La pantalla va en JPEG, siempre el último cuadro: si la red va lenta se saltan cuadros, no se atrasan.
  Sin sonido. Cerrar la ventana a la bandeja desconecta el móvil, y la página lo dice.

## Pruebas

`PhoneMirror.Tests` (xUnit) prueba la aplicación entera sin móviles ni adb real: lectura de
`adb devices -l`, `connect`/`pair` y la sesión contra un adb de mentira (`FakeAdb`, con reglas por
orden), el protocolo de scrcpy y el canal de control byte a byte contra un **servidor de réplica de
mentira** en loopback, el **descodificador H.264 de Windows** con un vídeo hecho a mano en las
pruebas (macrobloques I_PCM: el color de cada cuadro se sabe de antemano) y la conversión a BGRA,
y **las ventanas de verdad** (principal, Wi-Fi, «Acerca de», elegir instancia, arranque, bandeja)
en un hilo STA con una plataforma falsa (`Services/Desktop.cs`): conectar solo, vídeo, toques,
rueda, teclas, botones, portapapeles, capturas, arrastrar APK y ficheros, sin adb, abrir al
conectar. Nada toca el adb de verdad, la red, el portapapeles ni el registro de quien trabaja.

- **297 pruebas** (2026-12-26, todas en verde, también las que abren ventanas: `MainWindowTests` y
  `OtherWindowsTests`, con el menú de la bandeja y el de los cuadros de texto). Tardan unos **70 s**
  (`dotnet test`, con el equipo cargado; casi todo es esperar a la ventana y a los procesos del adb
  de mentira).
- Cobertura sobre toda la aplicación: **91,5 %** (3020 de 3302 líneas ejecutables, 2026-12-26). Antes 93,3 %
  (2026-10-03) con el script propio; baja por la medida común y por el código nuevo desde entonces.

**Cómo se cuenta «toda la app»** (`tools/cobertura.ps1`, General §8.6): la **medida común** de
todas las apps, `Mobile/Shared/cobertura-app.py` (desde el 2026-12-06; antes un script propio con
reglas parecidas). Solo cuenta código ejecutable: todos los `.cs` de la aplicación salvo `obj/`,
`bin/`, generados y el proyecto de pruebas; de lo que compila el banco, las líneas que marca coverlet
(sin excluir `CompilerGeneratedAttribute`: los `async` y las lambdas cuentan). Lo que queda sin
cubrir: los diálogos y `MessageBox` de Windows, el portapapeles y `Process.Start` de la plataforma de
verdad, el `MSIX` (dentro del paquete), algunos `HRESULT` de error de Media Foundation y ramas de
carrera de la sesión.

```
dotnet test PhoneMirror.Tests/PhoneMirror.Tests.csproj   # solo las pruebas
pwsh tools/cobertura.ps1                                 # pruebas + cobertura de toda la app + tiempo
pwsh tools/cobertura.ps1 --detalle                       # y la cifra de cada fichero
```

## A qué accede

- Al móvil, por adb: empuja `scrcpy-server` a `/data/local/tmp`, redirige un puerto local
  (27183–27282) a un socket abstracto y lanza el servidor con `app_process`. Al cerrar, mata el
  servidor y quita la redirección.
- Al portapapeles de Windows, solo cuando se pide (Ctrl+C / Ctrl+V / botones).
- A `Imágenes\Phone Mirror` para las capturas.

- Si se enciende el acceso web, a la red local: escucha en el puerto elegido (ver «Acceso web»).

No sale nada a internet. No guarda nada del móvil salvo lo que el usuario capture o copie.

## Qué puede romper

Nada del móvil: el servidor no toca datos, solo captura la pantalla e inyecta eventos de entrada.
Si se cierra mal, puede quedar una redirección `adb forward` colgada; `adb forward --remove-all`
la quita.
