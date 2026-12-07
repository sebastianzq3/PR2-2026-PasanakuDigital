// Dirección de la API que usa el frontend.
// - Si la página la sirve la propia API (http://localhost:5200 o http://<ip-del-servidor>:5200,
//   modo recomendado y modo red local), se usa el mismo origen automáticamente.
// - Si se abre como archivo (file://) o con Live Server (puertos 5500/5501), se usa la API local.
// Para un servidor distinto, reemplaza la expresión por la URL, por ejemplo:
//   window.PASANAKU_API_ORIGIN = "https://pasanaku.midominio.bo";
window.PASANAKU_API_ORIGIN =
    (location.protocol === "file:" || location.port === "5500" || location.port === "5501")
        ? "https://localhost:7056"
        : location.origin;
