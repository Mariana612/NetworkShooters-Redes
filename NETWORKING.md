# Servidor multijugador

El anfitrión ejecuta servidor y cliente en la misma instancia de Unity. Los demás jugadores se conectan directamente a la IP virtual de su VPN y al puerto indicado (7777 por defecto). La sala admite seis jugadores incluido el anfitrión. El anfitrión debe mantener la partida abierta; al salir, la sesión termina.

## Arquitectura

- Netcode for GameObjects 2.14 y Unity Transport sobre UDP.
- El servidor asigna el objeto de jugador y el punto de aparición, calcula movimiento y saltos, crea proyectiles y aplica daño.
- Los clientes envían entradas de movimiento, salto y disparo. NetworkTransform distribuye las posiciones. NetworkVariable distribuye salud, orientación, apodo y vidas.
- Cada conexión recibe un espacio y tres vidas nuevas. Al perder una vida, el servidor reaparece al jugador tras la animación de muerte. Al agotar las tres vidas queda eliminado hasta salir y volver a entrar. Una nueva conexión crea un jugador con tres vidas y limpia su HUD anterior.
- La aprobación de conexión asigna como máximo seis espacios simultáneos, incluido el anfitrión. El séptimo intento recibe el motivo de rechazo «Sala llena».
- La sala de espera muestra los apodos conectados. Solo el anfitrión puede iniciar, con al menos dos jugadores. El servidor sincroniza una cuenta regresiva de tres segundos y habilita los controles al terminar.
- Al quedar un único jugador con vidas, el servidor anuncia «Victoria de [apodo]» a todos. Si no queda ninguno, muestra «Empate». El anfitrión puede devolver el grupo a la sala de espera para jugar otra ronda.
- El servidor crea, recoge y elimina mejoras. Sus efectos de alcance, daño y triple disparo se aplican al crear proyectiles.
- La escena de inicio es `Assets/Scenes/SampleScene.unity`. El jugador local anterior permanece desactivado.

## Ejecutar

1. Abrir `SampleScene` y entrar en Play Mode o ejecutar una build del juego.
2. Conectar todos los equipos a la misma VPN. El anfitrión escribe su apodo y puerto, y pulsa **Crear sala como anfitrión**. El servidor escucha en todas las interfaces de red. Compartir su IP virtual de VPN y el puerto con los demás.
3. Los otros jugadores escriben su apodo, la **IP de VPN del anfitrión** y el mismo puerto, y pulsan **Unirse a la sala**. Solo el primer equipo crea la sala. `127.0.0.1` sirve únicamente para probar dos instancias en la misma computadora.
4. Controles: A/D para moverse, W para saltar y espacio para disparar. **Salir de la sala** cierra la conexión.
   En la sala de espera se ven los participantes; el anfitrión pulsa **Iniciar partida**. La partida comienza después de la cuenta regresiva de tres segundos.
5. Si la conexión remota falla, comprobar que ambos equipos estén en la misma VPN, que se use la IP virtual del anfitrión y que su firewall permita UDP en el puerto elegido (7777 por defecto).

## Verificación pendiente en equipos reales

La compilación se verificó en el Editor. En Play Mode se comprobó que el anfitrión inicia con tres vidas, pierde una al morir, reaparece con salud completa, y vuelve a tres vidas y un solo HUD tras salir y volver a crear la sala. También se comprobó la lógica que rechaza el séptimo espacio. Una build se conectó al Editor como segundo jugador: ambos vieron la sala, el cliente recibió el inicio y el anuncio de victoria, y volvió a la sala con tres vidas. Antes de dar por completada la prueba de red, ejecutar una build en un segundo equipo conectado a la VPN; comprobar conexión, movimiento, disparos, mejoras, desconexión, latencia y seis jugadores reales. Registrar errores de consola y latencia observada. No se ha realizado esa prueba física desde este equipo.

## Límites actuales

No hay migración de anfitrión ni reconexión automática. El movimiento del cliente espera la respuesta del servidor; no se ha implementado predicción y reconciliación. Para partidas competitivas con alta latencia sería una siguiente fase. La interfaz de sala usa OnGUI como pantalla funcional inicial.
