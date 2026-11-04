// Frontend de ConviTEC: consulta el endpoint de salud para mostrar la sede local.
document.addEventListener("DOMContentLoaded", async () => {
  const etiquetaSede = document.getElementById("nombre-sede");
  try {
    const respuesta = await fetch("/api/salud");
    if (!respuesta.ok) {
      throw new Error(`HTTP ${respuesta.status}`);
    }
    const datos = await respuesta.json();
    etiquetaSede.textContent = datos.sede;
  } catch (error) {
    etiquetaSede.textContent = "sin conexión con el backend";
    console.error("No se pudo consultar /api/salud:", error);
  }
});
