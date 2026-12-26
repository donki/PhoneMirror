# Descripción de Store — Español (España)

Todo lo de aquí es para pegar tal cual en el formulario de Partner Center.

**Publicada en la Microsoft Store** (Josep, 2026-09-29: «En Microsoft Store», 240 mercados, gratis):
https://apps.microsoft.com/detail/9N0S24Z4DLS1 · id. de Store `9N0S24Z4DLS1`. Para cada versión nueva basta con
subir el MSIX (con versión mayor que la publicada) y pegar aquí lo que cambie de la ficha.

---

## Nombre del producto

```
sOC Phone Mirror
```

## Descripción

```
Incluye adb (Android platform-tools de Google, Apache 2.0): no hace falta instalar nada más.

sOC Phone Mirror enseña la pantalla de tu móvil Android en una ventana de Windows y te deja manejarlo
desde el PC: tocas con el ratón, escribes con el teclado y arrastras ficheros.

Conectas el móvil por USB, pulsas conectar y ya está. La ventana se adapta sola al móvil: si abres un
juego o un vídeo en apaisado, la ventana se pone apaisada con él.

QUÉ PUEDES HACER
• Tocar, deslizar y desplazar con el ratón; botón derecho para atrás y central para inicio.
• Escribir con el teclado del PC, con tu distribución de teclado.
• Copiar y pegar en los dos sentidos (Ctrl+C / Ctrl+V).
• Botones de atrás, inicio, recientes, notificaciones, apagar la pantalla, girar y volumen.
• Guardar una captura de la pantalla del móvil con un clic.
• Arrastrar un APK para instalarlo, o cualquier fichero para copiarlo al móvil.
• Abrir una ventana por móvil si tienes varios conectados.
• Ver y manejar el móvil desde el navegador de otro equipo de tu red, con usuario y contraseña
  (apagado de fábrica).

NADA SALE A INTERNET
Todo va entre el PC y el móvil, por el cable USB o por tu Wi-Fi. Solo si enciendes el acceso web la
pantalla va también, cifrada, a los navegadores de tu red que entren con la contraseña. No hay servidor, no hay cuenta, no sale nada a
internet. Sin anuncios, sin rastreadores y sin analítica.

QUÉ NECESITA
Un móvil o tablet Android (5.0 o superior) con la depuración USB activada (Ajustes › Opciones de
desarrollador). En Xiaomi, Redmi y POCO hay que activar además «Depuración USB (ajustes de
seguridad)»: sin eso se ve la pantalla pero el ratón y el teclado no la controlan. adb (las
platform-tools de Android de Google) va incluido en la aplicación.

Software libre bajo licencia MIT. En español y en inglés, con modo claro y oscuro.
```

## Novedades de esta versión

```
Acceso web: enciéndelo con el botón del globo y maneja el móvil desde el navegador de otro equipo de tu
red. Con usuario y contraseña, cifrado y apagado de fábrica.
Menú del botón derecho en los cuadros de texto. Ya no se queda esperando si adb no contesta.
```

Nota del envío del 2026-09-15 (rechazado por 10.1.2.10 «adb no encontrado» y 10.2.4.1 «dependencia no
declarada»): desde la 2026.9.16.1 adb va **dentro del paquete** (Apache 2.0), así que no hay
dependencia externa que declarar; la primera línea de la descripción lo dice igualmente.

## Características del producto

```
La pantalla del móvil en una ventana de Windows
Tocar, deslizar y escribir desde el PC
La ventana se adapta al móvil, también en apaisado
Portapapeles compartido en los dos sentidos
Atrás, inicio, recientes, notificaciones, pantalla, giro y volumen
Captura de pantalla con un clic
Arrastrar un APK para instalarlo o un fichero para copiarlo
Una ventana por cada móvil conectado
Acceso web desde tu red, con contraseña y apagado de fábrica
Nada sale a internet
Software libre, en español y en inglés, claro y oscuro
```

## Palabras clave

```
android, espejo, pantalla, scrcpy, usb, adb, móvil, tablet, control remoto
```

## Capturas de pantalla

En `capturas/` (1600x900):

| Fichero | Qué se ve |
|---|---|
| `01-espejo.png` | La ventana con la tablet en vertical, con la barra de botones |
| `02-apaisado.png` | La misma ventana tras girar la tablet: se adapta sola |
| `03-acerca-de.png` | «Acerca de»: privacidad, licencia y aviso legal |

## Logotipos

En `logos/`, con los mismos nombres y tamaños que en Task Manager (póster 9:16, caja 1:1, icono
300/150/71 y superhéroe 16:9, que solo hace falta si se sube un tráiler).

## Declaración de privacidad (para el campo «URL de la política de privacidad»)

Vale la misma página de política del catálogo (ver `constitution/CONSTITUCION-WEB.md`), con el
párrafo específico: «sOC Phone Mirror no recoge ningún dato. Toda la comunicación se hace
entre el PC y el móvil, por USB o por tu red; si enciendes el acceso web, la pantalla va cifrada a los
navegadores de tu red que entren con la contraseña. Nada sale a internet.»
