# Unity_Quest3_PassthroughCamera

Proyecto de captura y exportación de imágenes estéreo y metadatos desde **Meta Quest 3** utilizando **Unity** y la **Passthrough Camera API** de Meta.

---

## Descripción general

Este repositorio recoge un desarrollo propio orientado a un **Trabajo Fin de Grado (TFG)**, cuyo objetivo es construir un pipeline experimental de captura de datos para **visión artificial en realidad mixta (MR)**.

El sistema permite capturar imágenes de las cámaras del visor (izquierda y derecha) junto con información espacial y temporal (poses, intrínsecos, timestamps, etc.), generando un dataset estructurado para su análisis posterior.

---

## Imagen del sistema en ejecución

![Captura del proyecto en ejecución](./Media/captura-proyecto.jpg)

---

## Objetivo del proyecto

El objetivo principal es generar un conjunto de datos estructurado a partir de la Passthrough Camera API de Quest 3, útil para:

* Visión artificial aplicada a realidad mixta
* Alineación cámara-mundo
* Análisis espacial en entornos reales
* Procesamiento offline de imágenes estéreo
* Generación de datasets para investigación

---

## Origen del proyecto

Este proyecto es una adaptación académica basada en el repositorio oficial de Meta:

* Repositorio original: https://github.com/oculus-samples/Unity-PassthroughCameraApiSamples

A partir de esta base, el proyecto ha sido adaptado para centrarse en un flujo específico de **captura, exportación y organización de datos** con fines académicos y experimentales.

---

## Funcionalidades principales

* Captura simultánea de imágenes de cámara izquierda y derecha
* Exportación de imágenes en formato PNG
* Exportación de metadatos por frame en formato JSON
* Registro de poses de cámara en cada frame
* Registro de poses de controladores
* Exportación de parámetros intrínsecos de cámara
* Control de inicio y parada de grabación mediante mandos
* Interfaz visual en la escena con estado del sistema

---

## Scripts principales

* `CameraCapture.cs`
  Captura imágenes, timestamps, poses e intrínsecos desde la Passthrough Camera API.

* `FileDataExporter.cs`
  Guarda en disco imágenes y metadatos estructurados por frame.

* `RecordingController.cs`
  Controla el inicio y la detención de la grabación mediante los botones del controlador.

* `RecordingUIOverlay.cs`
  Muestra información visual en escena (estado de grabación e instrucciones).

* `DebugDataExporter.cs`
  Exportación simplificada para depuración y pruebas.

---

## Estructura de los datos exportados

Los datos se almacenan en:

```
Application.persistentDataPath
```

Estructura generada:

```
ExportedData/
  session_YYYYMMDD_HHMMSS/
    frame_NNNNNN/
      left.png
      right.png
      metadata.json
```

Cada frame contiene:

* Imagen izquierda
* Imagen derecha
* Metadatos (pose, timestamp, intrínsecos, etc.)

---

## Requisitos

* Unity **6000.0.38f1** o superior
* Meta Quest 3
* Meta MR Utility Kit (MRUK)
* Permiso: `horizonos.permission.HEADSET_CAMERA`
* Proyecto configurado con Passthrough habilitado

---

## Ejecución

1. Abrir el proyecto en Unity
2. Verificar dependencias de Meta (MRUK, configuración XR)
3. Abrir la escena de captura
4. Compilar e instalar en Quest 3
5. Ejecutar la aplicación

Controles:

* **A / X** → Iniciar grabación
* **B / Y** → Detener grabación

---

## Notas importantes

* La Passthrough Camera API requiere un dispositivo físico compatible
* XR Simulator no soporta este flujo de captura
* Meta Horizon Link no permite acceder a la cámara passthrough para este uso

---

## Estado del proyecto

Proyecto funcional orientado a captura y exportación de datos para experimentación en visión artificial en MR.

---

## Licencia

Este repositorio mantiene la referencia a la licencia original del proyecto base de Meta.

Consulta el archivo: `LICENSE.txt`

---

## Atribución

Basado en trabajo original de:

**Meta Platforms, Inc. and affiliates**

Adaptado y extendido para un proyecto académico (TFG).
