# Servidor multijugador

El anfitrión ejecuta servidor y cliente en la misma instancia de Unity. Los demás jugadores se conectan directamente a la IP virtual de su VPN y al puerto indicado (7777 por defecto). La sala admite seis jugadores incluido el anfitrión. El anfitrión debe mantener la partida abierta; al salir, la sesión termina.

## Arquitectura

- Netcode for GameObjects 2.14 y Unity Transport sobre UDP.
- El servidor asigna el objeto de jugador y el punto de aparición, calcula movimiento y saltos, crea proyectiles y aplica daño.
- Los clientes envían entradas de movimiento, salto y disparo. NetworkTransform distribuye las posiciones. NetworkVariable distribuye salud y orientación.
- El servidor crea, recoge y elimina mejoras. Sus efectos de alcance, daño y triple disparo se aplican al crear proyectiles.
- La escena de inicio es `Assets/Scenes/SampleScene.unity`. El jugador local anterior permanece desactivado.

## Ejecutar

1. Abrir `SampleScene` y entrar en Play Mode o ejecutar una build del juego.
2. Conectar todos los equipos a la misma VPN. El anfitrión escribe su IP virtual en el campo **IP VPN** y el puerto, y pulsa **Crear sala**. Compartir esos datos con los demás.
3. Los otros jugadores escriben esa IP y puerto y pulsan **Unirse**.
4. Controles: A/D para moverse, W para saltar y espacio para disparar. **Salir de la sala** cierra la conexión.

## Verificación pendiente en equipos reales

La compilación y una partida local con un jugador y un proyectil se verificaron en el Editor. Antes de dar por completada la prueba de red, ejecutar una build en un segundo equipo conectado a la VPN; comprobar conexión, movimiento, disparos, mejoras, desconexión, latencia y límite de seis jugadores. Registrar errores de consola y latencia observada. No se ha realizado esa prueba física desde este equipo.

## Límites actuales

No hay migración de anfitrión ni reconexión automática. El movimiento del cliente espera la respuesta del servidor; no se ha implementado predicción y reconciliación. Para partidas competitivas con alta latencia sería una siguiente fase. La interfaz de sala usa OnGUI como pantalla funcional inicial.