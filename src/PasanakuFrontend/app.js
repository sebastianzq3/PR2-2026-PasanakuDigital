// El origen de la API se define en config.js (un solo lugar para el despliegue)
const API_ORIGIN = window.PASANAKU_API_ORIGIN || "https://localhost:7056";
const API_ROOT = `${API_ORIGIN}/api`;

let idGrupoActivo = null;
let montoCuotaActual = 0;
let dashboardActual = null;
let usuariosDisponibles = [];
let turnosSeleccionados = [];
let intervaloBloqueoLogin = null;
let sorteoEnCurso = false;
let telegramConfigurado = false; // el servidor tiene un bot de Telegram activo

document.addEventListener("DOMContentLoaded", () => {
    verificarSesion();
});

function obtenerHeadersAuth() {
    const token = localStorage.getItem("pasanaku_token");
    return {
        "Content-Type": "application/json",
        "Authorization": `Bearer ${token}`
    };
}

function obtenerHeadersAuthSinContentType() {
    const token = localStorage.getItem("pasanaku_token");
    return {
        "Authorization": `Bearer ${token}`
    };
}

// Escapa texto ingresado por usuarios antes de insertarlo con innerHTML (evita XSS)
function escaparHtml(valor) {
    return String(valor ?? "")
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}

// Petición autenticada con JSON. Cierra sesión ante 401 y lanza Error con el mensaje del servidor.
async function apiJson(ruta, opciones = {}) {
    const response = await fetch(`${API_ROOT}${ruta}`, {
        ...opciones,
        headers: obtenerHeadersAuth()
    });

    if (response.status === 401) {
        cerrarSesion();
        throw new Error("Tu sesión expiró. Inicia sesión nuevamente.");
    }

    let data = null;
    try { data = await response.json(); } catch { data = null; }

    if (!response.ok) {
        throw new Error((data && data.mensaje) || `Error del servidor (${response.status}).`);
    }
    return data;
}

// ==========================================
// 1. AUTENTICACIÓN JWT + MANEJO ANTI-BOT 429
// ==========================================
function verificarSesion() {
    const token = localStorage.getItem("pasanaku_token");
    const nombreUsuario = localStorage.getItem("pasanaku_usuario");

    if (token) {
        document.getElementById("vistaLogin").classList.add("oculto");
        document.getElementById("vistaDashboard").classList.remove("oculto");
        document.getElementById("nombreUsuarioActivo").textContent = nombreUsuario || "Participante";
        inicializarDashboard();
    } else {
        document.getElementById("vistaLogin").classList.remove("oculto");
        document.getElementById("vistaDashboard").classList.add("oculto");
    }
}

async function iniciarSesion(event) {
    event.preventDefault();
    const correo = document.getElementById("loginCorreo").value;
    const password = document.getElementById("loginPassword").value;
    const alertaLogin = document.getElementById("alertaLogin");

    try {
        const response = await fetch(`${API_ROOT}/Auth/login`, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ correo, password })
        });

        const data = await response.json();

        // Manejo explícito de IP bloqueada temporalmente (HTTP 429)
        if (response.status === 429) {
            iniciarTemporizadorBloqueo(data.mensaje, data.segundosRestantes || 300);
            return;
        }

        if (!response.ok) throw new Error(data.mensaje || "Credenciales inválidas.");

        if (intervaloBloqueoLogin) clearInterval(intervaloBloqueoLogin);
        localStorage.setItem("pasanaku_token", data.token);
        localStorage.setItem("pasanaku_usuario", data.usuario.nombreCompleto);
        alertaLogin.classList.add("oculto");
        verificarSesion();
    } catch (error) {
        alertaLogin.textContent = error.message;
        alertaLogin.classList.remove("oculto");
    }
}

function iniciarTemporizadorBloqueo(mensajeBase, segundosIniciales) {
    if (intervaloBloqueoLogin) clearInterval(intervaloBloqueoLogin);

    const alertaLogin = document.getElementById("alertaLogin");
    const btnLogin = document.getElementById("btnSubmitLogin");
    let restantes = segundosIniciales;

    const actualizarTexto = () => {
        const min = Math.floor(restantes / 60);
        const seg = restantes % 60;
        const formatoTiempo = `${min}m ${seg < 10 ? "0" : ""}${seg}s`;
        alertaLogin.textContent = `${mensajeBase} Podrás intentarlo de nuevo en ${formatoTiempo}.`;
        alertaLogin.classList.remove("oculto");
    };

    btnLogin.disabled = true;
    actualizarTexto();

    intervaloBloqueoLogin = setInterval(() => {
        restantes--;
        if (restantes <= 0) {
            clearInterval(intervaloBloqueoLogin);
            btnLogin.disabled = false;
            alertaLogin.textContent = "El bloqueo temporal ha finalizado. Ya puedes intentar iniciar sesión nuevamente.";
        } else {
            actualizarTexto();
        }
    }, 1000);
}

function cerrarSesion() {
    localStorage.removeItem("pasanaku_token");
    localStorage.removeItem("pasanaku_usuario");
    verificarSesion();
}

// ==========================================
// 2. CARGA DE GRUPOS Y DASHBOARD
// ==========================================
async function inicializarDashboard() {
    try {
        telegramConfigurado = !!(await apiJson("/Telegram/estado")).configurado;
    } catch {
        telegramConfigurado = false;
    }
    await cargarListaDeGrupos();
    await cargarDashboard();
}

async function cargarListaDeGrupos() {
    try {
        const grupos = await apiJson("/Pasanaku/grupos");
        const selector = document.getElementById("selectorGrupo");
        selector.innerHTML = "";

        grupos.forEach(g => {
            const option = document.createElement("option");
            option.value = g.idGrupo;
            option.textContent = `${g.nombre} · ${bs(g.montoCuota)}${g.estado === "Activo" ? "" : ` (${g.estado.toLowerCase()})`}`;
            selector.appendChild(option);
        });

        if (grupos.length > 0) {
            if (!grupos.some(g => g.idGrupo === idGrupoActivo)) {
                idGrupoActivo = grupos[0].idGrupo;
            }
            selector.value = idGrupoActivo;
        } else {
            idGrupoActivo = null;
        }

        selector.classList.toggle("oculto", grupos.length === 0);
        document.getElementById("estadoSinGrupos").classList.toggle("oculto", grupos.length > 0);
        document.getElementById("contenidoGrupo").classList.toggle("oculto", grupos.length === 0);
    } catch (error) {
        mostrarAlerta("Error al cargar la lista de grupos: " + error.message, true);
    }
}

function cambiarGrupoSeleccionado() {
    const selector = document.getElementById("selectorGrupo");
    idGrupoActivo = parseInt(selector.value);
    cargarDashboard();
}

async function cargarDashboard() {
    if (!idGrupoActivo) {
        document.getElementById("nombreGrupo").textContent = "Pasanaku Digital";
        document.getElementById("frecuenciaGrupo").textContent = "Sin grupos";
        document.getElementById("accionesOrganizador").classList.add("oculto");
        return;
    }

    try {
        const data = await apiJson(`/Pasanaku/grupo/${idGrupoActivo}`);
        renderizarDashboard(data);
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

// ---------- Formato y utilidades de presentación ----------
const formatoBs = new Intl.NumberFormat("es-BO", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
function bs(monto) {
    return `Bs ${formatoBs.format(Number(monto) || 0)}`;
}

function icono(nombre) {
    return `<svg class="ico" aria-hidden="true"><use href="#i-${nombre}"/></svg>`;
}

function iniciales(nombre) {
    const partes = String(nombre || "?").trim().split(/\s+/);
    return ((partes[0]?.[0] || "") + (partes.length > 1 ? partes[partes.length - 1][0] : "")).toUpperCase();
}

// Color estable por persona, tomado de la paleta del textil
const COLORES_AVATAR = ["#a3322a", "#2e6a4e", "#7a5513", "#3d4f7a", "#6b3a5e", "#1f5f66", "#8a4b1c", "#4b4439"];
function colorAvatar(id) {
    return COLORES_AVATAR[Math.abs(Number(id) || 0) % COLORES_AVATAR.length];
}

// Fecha límite de pago del ciclo (misma regla que los avisos de Telegram en el servidor):
// el ciclo 1 vence en la fecha de inicio y cada ciclo siguiente 7, 14 días o un mes después.
function fechaVencimiento(fechaInicioIso, frecuencia, ciclo) {
    const [a, m, d] = String(fechaInicioIso || "").slice(0, 10).split("-").map(Number);
    if (!a || !m || !d) return null;
    const pasos = Math.max(0, ciclo - 1);
    if (frecuencia === "Mensual") {
        const ultimoDia = new Date(a, m - 1 + pasos + 1, 0).getDate();
        return new Date(a, m - 1 + pasos, Math.min(d, ultimoDia));
    }
    return new Date(a, m - 1, d + (frecuencia === "Quincenal" ? 14 : 7) * pasos);
}

function diasHasta(fecha) {
    const hoy = new Date();
    hoy.setHours(0, 0, 0, 0);
    return Math.round((fecha - hoy) / 86400000);
}

function fechaLarga(fecha) {
    return fecha.toLocaleDateString("es-BO", { weekday: "short", day: "numeric", month: "short" });
}

function textoPlazo(dias) {
    if (dias < 0) return `atrasada ${-dias} ${dias === -1 ? "día" : "días"}`;
    if (dias === 0) return "vence hoy";
    if (dias === 1) return "vence mañana";
    return `vence en ${dias} días`;
}

function renderizarDashboard(data) {
    dashboardActual = data;
    montoCuotaActual = data.montoCuota;
    const activo = data.estadoGrupo === "Activo";

    document.getElementById("nombreGrupo").textContent = data.nombreGrupo;
    document.getElementById("frecuenciaGrupo").textContent = `Pasanaku ${data.frecuencia.toLowerCase()}`;
    document.getElementById("fechaInicio").textContent = data.fechaInicio;
    document.getElementById("nombreOrganizador").textContent =
        data.esOrganizador ? "tú" : (data.nombreOrganizador || "sin asignar");
    const pill = document.getElementById("estadoGrupo");
    pill.textContent = data.estadoGrupo;
    pill.dataset.estado = data.estadoGrupo;
    document.getElementById("accionesOrganizador").classList.toggle("oculto", !(data.esOrganizador && activo));

    document.getElementById("cicloActual").textContent = `Turno ${data.cicloActual} de ${data.totalMiembros}`;
    document.getElementById("montoCuota").textContent = bs(data.montoCuota);
    document.getElementById("pozoTotal").textContent = bs(data.pozoTotal);
    document.getElementById("progresoRecaudacion").innerHTML =
        `Recaudado: <strong>${bs(data.montoRecaudadoCiclo)}</strong> de ${bs(data.pozoTotal)}`;

    const vence = activo ? fechaVencimiento(data.fechaInicioIso, data.frecuencia, data.cicloActual) : null;
    const diasVence = vence ? diasHasta(vence) : null;
    const elFecha = document.getElementById("fechaLimite");
    elFecha.innerHTML = vence
        ? `${escaparHtml(fechaLarga(vence))}<span class="cifra-nota"> · ${
              diasVence < 0 ? `hace ${-diasVence} d` : diasVence === 0 ? "hoy" : diasVence === 1 ? "mañana" : `en ${diasVence} días`}</span>`
        : "—";

    const receptorEsYo = data.receptorActual && data.receptorActual.idUsuario === data.idUsuarioSesion;
    if (data.estadoGrupo === "Finalizado") {
        document.getElementById("nombreReceptor").textContent = "Pasanaku completado";
        document.getElementById("detalleReceptor").textContent = "Todos los participantes recibieron su pozo.";
    } else if (data.estadoGrupo === "Cancelado") {
        document.getElementById("nombreReceptor").textContent = "Pasanaku cancelado";
        document.getElementById("detalleReceptor").textContent = "El organizador lo canceló. El historial de pagos se conserva.";
    } else if (data.receptorActual) {
        document.getElementById("nombreReceptor").textContent =
            receptorEsYo ? `${data.receptorActual.nombreCompleto} (tú)` : data.receptorActual.nombreCompleto;
        document.getElementById("detalleReceptor").innerHTML =
            `Recibe <strong>${bs(data.pozoTotal)}</strong> al cerrar el turno · Cel. ${escaparHtml(data.receptorActual.telefono)}`;
    }

    const pagadosCount = data.miembros.filter(m => m.pagoCicloActual).length;
    const porcentaje = data.totalMiembros > 0 ? (pagadosCount / data.totalMiembros) * 100 : 0;
    const barra = document.getElementById("barraProgreso");
    barra.style.width = `${porcentaje}%`;
    barra.classList.toggle("completo", pagadosCount === data.totalMiembros && data.totalMiembros > 0);
    document.getElementById("contadorPagos").textContent = `${pagadosCount} de ${data.totalMiembros} pagaron`;

    // Solo el organizador entrega el pozo, cierra el turno y envía recordatorios
    const btnAvanzar = document.getElementById("btnAvanzarTurno");
    btnAvanzar.classList.toggle("oculto", !data.esOrganizador || !activo);
    btnAvanzar.disabled = (pagadosCount < data.totalMiembros) || !activo;
    btnAvanzar.title = btnAvanzar.disabled ? "Se habilita cuando todos pagaron la cuota del turno." : "";
    document.getElementById("btnRecordarTelegram").classList.toggle(
        "oculto", !(telegramConfigurado && data.esOrganizador && activo && pagadosCount < data.totalMiembros));

    renderizarMiCuota(data, activo, vence, diasVence, receptorEsYo);
    renderizarLineaTurnos(data, activo);

    const contenedor = document.getElementById("listaMiembros");
    contenedor.innerHTML = "";

    const ordenados = [...data.miembros].sort((a, b) => a.turnoCobro - b.turnoCobro);
    ordenados.forEach(miembro => {
        const esTurnoActual = miembro.turnoCobro === data.cicloActual && activo;
        const esYo = miembro.idUsuario === data.idUsuarioSesion;
        // El organizador registra cualquier pago; cada participante solo el suyo
        const puedePagar = data.esOrganizador || esYo;
        const card = document.createElement("article");
        card.className = `miembro ${esTurnoActual ? "es-receptor" : ""}`;

        const nombreHtml = escaparHtml(miembro.nombreCompleto);
        const nombreAtributo = escaparHtml(JSON.stringify(miembro.nombreCompleto));
        const urlAtributo = escaparHtml(JSON.stringify(miembro.comprobanteUrl || ""));

        const chipPago = miembro.pagoCicloActual
            ? `<span class="chip chip-ok">${icono("check")}Pagó</span>`
            : `<span class="chip chip-pendiente">${icono("clock")}Pendiente</span>`;
        const chipCobro = esTurnoActual
            ? `<span class="chip chip-oro">${icono("gift")}Cobra este turno</span>`
            : miembro.estadoCobro === "Cobrado" ? `<span class="chip">Ya cobró</span>` : "";

        let accion;
        if (miembro.pagoCicloActual) {
            accion = miembro.comprobanteUrl
                ? `<button class="btn btn-secundario btn-chico" onclick="verComprobante(${urlAtributo}, ${nombreAtributo})">${icono("clip")}Ver comprobante</button>`
                : `<span class="btn btn-ok btn-chico" aria-disabled="true">${icono("check")}Aporte registrado</span>`;
        } else if (activo && puedePagar) {
            accion = `<button class="btn btn-primario btn-chico" onclick="abrirModalPago(${miembro.idUsuario}, ${nombreAtributo})">
                          Registrar pago · ${bs(data.montoCuota)}</button>`;
        } else {
            accion = `<span class="btn btn-texto btn-chico" aria-disabled="true">${activo ? "Esperando su pago" : "Sin pagos pendientes"}</span>`;
        }

        card.innerHTML = `
            <div class="miembro-top">
                <span class="avatar" style="--av:${colorAvatar(miembro.idUsuario)}" aria-hidden="true">${escaparHtml(iniciales(miembro.nombreCompleto))}</span>
                <div>
                    <div class="miembro-nombre">${nombreHtml}</div>
                    <div class="miembro-sub">Turno ${miembro.turnoCobro} · Cel. ${escaparHtml(miembro.telefono)}</div>
                </div>
            </div>
            <div class="miembro-chips">
                ${esYo ? `<span class="chip chip-tu">Tú</span>` : ""}${chipPago}${chipCobro}
            </div>
            ${miembro.fechaPagoCicloActual ? `<p class="miembro-fecha">Pagado el ${escaparHtml(miembro.fechaPagoCicloActual)}</p>` : ""}
            <div class="miembro-acciones">${accion}</div>
        `;
        contenedor.appendChild(card);
    });
}

// Aviso personal: lo primero que ve cada participante es si le toca pagar
function renderizarMiCuota(data, activo, vence, diasVence, receptorEsYo) {
    const aviso = document.getElementById("miCuotaAviso");
    const yo = data.miembros.find(m => m.idUsuario === data.idUsuarioSesion);
    if (!activo || !yo) {
        aviso.classList.add("oculto");
        return;
    }

    const extraCobro = receptorEsYo ? ` Este turno <strong>cobras tú</strong>: ${bs(data.pozoTotal)}.` : "";
    aviso.classList.remove("oculto", "al-dia", "atrasada");

    if (yo.pagoCicloActual) {
        aviso.classList.add("al-dia");
        aviso.innerHTML = `${icono("check")}<p class="mi-cuota-texto"><strong>Estás al día.</strong> Ya pagaste tu cuota del turno ${data.cicloActual}.${extraCobro}</p>`;
        return;
    }

    if (diasVence !== null && diasVence < 0) aviso.classList.add("atrasada");
    const plazo = vence ? ` — <strong>${textoPlazo(diasVence)}</strong> (${escaparHtml(fechaLarga(vence))})` : "";
    const nombreAtributo = escaparHtml(JSON.stringify(yo.nombreCompleto));
    aviso.innerHTML = `
        ${icono(diasVence !== null && diasVence < 0 ? "alert" : "clock")}
        <p class="mi-cuota-texto">Te toca pagar <strong>${bs(data.montoCuota)}</strong>${plazo}.${extraCobro}</p>
        <button class="btn btn-primario btn-chico" onclick="abrirModalPago(${yo.idUsuario}, ${nombreAtributo})">Registrar mi pago</button>`;
}

// Orden de cobro: quién ya cobró, quién cobra ahora y quién sigue
function renderizarLineaTurnos(data, activo) {
    const lista = document.getElementById("lineaTurnos");
    const ordenados = [...data.miembros].sort((a, b) => a.turnoCobro - b.turnoCobro);
    lista.innerHTML = ordenados.map(m => {
        const cobrado = m.estadoCobro === "Cobrado";
        const actual = activo && m.turnoCobro === data.cicloActual;
        const clase = [cobrado ? "cobrado" : "", actual ? "actual" : "", m.idUsuario === data.idUsuarioSesion ? "es-yo" : ""].join(" ");
        const estado = cobrado ? "Ya cobró" : actual ? "Cobra ahora" : "Por cobrar";
        return `<li class="${clase}">
                    <span class="lt-rombo">${m.turnoCobro}</span>
                    <span class="lt-nombre">${escaparHtml(m.nombreCompleto)}</span>
                    <span class="lt-estado">${estado}</span>
                </li>`;
    }).join("");
}

// ==========================================
// 3. PAGOS CON COMPROBANTE Y VISOR
// ==========================================
function abrirModalPago(idUsuario, nombreCompleto) {
    document.getElementById("formRegistrarPago").reset();
    document.getElementById("pagoIdUsuario").value = idUsuario;
    document.getElementById("pagoInfoParticipante").textContent =
        `${nombreCompleto} · cuota del turno ${dashboardActual ? dashboardActual.cicloActual : ""}: ${bs(montoCuotaActual)}`;

    document.getElementById("previewComprobanteBox").classList.add("oculto");
    document.getElementById("previewImagen").classList.add("oculto");
    document.getElementById("previewPdfBadge").classList.add("oculto");

    document.getElementById("modalPago").classList.remove("oculto");
}

function previsualizarComprobante(event) {
    const archivo = event.target.files[0];
    const box = document.getElementById("previewComprobanteBox");
    const img = document.getElementById("previewImagen");
    const pdfBadge = document.getElementById("previewPdfBadge");

    if (!archivo) {
        box.classList.add("oculto");
        return;
    }

    box.classList.remove("oculto");

    if (archivo.type.startsWith("image/")) {
        const reader = new FileReader();
        reader.onload = e => {
            img.src = e.target.result;
            img.classList.remove("oculto");
            pdfBadge.classList.add("oculto");
        };
        reader.readAsDataURL(archivo);
    } else {
        img.classList.add("oculto");
        pdfBadge.textContent = `PDF seleccionado: ${archivo.name}`;
        pdfBadge.classList.remove("oculto");
    }
}

async function confirmarPagoConComprobante(event) {
    event.preventDefault();

    const idUsuario = document.getElementById("pagoIdUsuario").value;
    const inputArchivo = document.getElementById("pagoArchivoComprobante");
    const archivo = inputArchivo.files[0];

    if (!archivo) {
        mostrarAlerta("Debes seleccionar un archivo de comprobante antes de confirmar.", true);
        return;
    }

    const formData = new FormData();
    formData.append("IdGrupo", idGrupoActivo);
    formData.append("IdUsuario", idUsuario);
    formData.append("Comprobante", archivo);

    const btn = document.getElementById("btnConfirmarPago");
    btn.disabled = true;
    btn.textContent = "Subiendo comprobante…";

    try {
        // IMPORTANTE: No definir Content-Type manualmente al usar FormData
        const response = await fetch(`${API_ROOT}/Pasanaku/pagar`, {
            method: "POST",
            headers: obtenerHeadersAuthSinContentType(),
            body: formData
        });

        const result = await response.json();
        if (!response.ok) throw new Error(result.mensaje || "Error al registrar el pago.");

        cerrarModales();
        mostrarAlerta(result.mensaje, false);
        await cargarDashboard();
    } catch (error) {
        mostrarAlerta(error.message, true);
    } finally {
        btn.disabled = false;
        btn.textContent = "Confirmar pago";
    }
}

function verComprobante(urlRelativa, nombreParticipante) {
    const urlCompleta = `${API_ORIGIN}${urlRelativa}`;
    const contenedor = document.getElementById("contenedorComprobanteVisual");
    const linkDescarga = document.getElementById("linkDescargarComprobante");

    document.getElementById("tituloVerComprobante").textContent = `Comprobante de ${nombreParticipante}`;
    linkDescarga.href = urlCompleta;

    if (urlRelativa.toLowerCase().endsWith(".pdf")) {
        contenedor.innerHTML = `<iframe src="${escaparHtml(urlCompleta)}" title="Comprobante PDF"></iframe>`;
    } else {
        contenedor.innerHTML = `<img src="${escaparHtml(urlCompleta)}" alt="Comprobante de pago de ${escaparHtml(nombreParticipante)}">`;
    }

    document.getElementById("modalVerComprobante").classList.remove("oculto");
}

async function entregarPozoYAvanzar() {
    if (!confirm("¿Confirmas que el pozo fue entregado al receptor y deseas cerrar este turno?")) return;

    const btnAvanzar = document.getElementById("btnAvanzarTurno");
    btnAvanzar.disabled = true; // evita doble clic mientras se procesa
    try {
        const result = await apiJson(`/Pasanaku/grupo/${idGrupoActivo}/avanzar-turno`, { method: "POST" });

        mostrarAlerta(result.mensaje, false);
        await cargarListaDeGrupos();
        await cargarDashboard();
    } catch (error) {
        mostrarAlerta(error.message, true);
        await cargarDashboard();
    }
}

// ==========================================
// 4. PARTICIPANTES, GRUPOS Y SORTEO ALEATORIO
// ==========================================
function abrirModalUsuario() {
    document.getElementById("formNuevoUsuario").reset();
    document.getElementById("modalUsuario").classList.remove("oculto");
}

async function guardarNuevoUsuario(event) {
    event.preventDefault();
    const payload = {
        nombre: document.getElementById("usuNombre").value,
        apellido: document.getElementById("usuApellido").value,
        telefono: document.getElementById("usuTelefono").value,
        correo: document.getElementById("usuCorreo").value,
        password: document.getElementById("usuPassword").value
    };

    try {
        const response = await fetch(`${API_ROOT}/Auth/registrar`, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(payload)
        });

        const data = await response.json();
        if (!response.ok) throw new Error(data.mensaje || "Error al registrar participante.");

        cerrarModales();
        mostrarAlerta(data.mensaje, false);
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

async function abrirModalGrupo() {
    document.getElementById("formNuevoGrupo").reset();
    document.getElementById("grpFecha").valueAsDate = new Date();
    document.getElementById("estadoSorteo").classList.add("oculto");
    turnosSeleccionados = [];

    try {
        usuariosDisponibles = await apiJson("/Pasanaku/usuarios");
        actualizarSelectUsuariosDisponibles();
        renderizarListaTurnos();
        document.getElementById("modalGrupo").classList.remove("oculto");
    } catch (error) {
        mostrarAlerta("No se pudieron cargar los usuarios: " + error.message, true);
    }
}

function actualizarSelectUsuariosDisponibles() {
    const select = document.getElementById("selectUsuarioDisponible");
    select.innerHTML = "";

    const restantes = usuariosDisponibles.filter(
        u => !turnosSeleccionados.some(t => t.idUsuario === u.idUsuario)
    );

    restantes.forEach(u => {
        const opt = document.createElement("option");
        opt.value = u.idUsuario;
        opt.textContent = `${u.nombreCompleto} (${u.telefono})`;
        select.appendChild(opt);
    });
}

function agregarParticipanteATurno() {
    if (sorteoEnCurso) return;
    const select = document.getElementById("selectUsuarioDisponible");
    const idSeleccionado = parseInt(select.value);
    if (!idSeleccionado) return;

    const usuario = usuariosDisponibles.find(u => u.idUsuario === idSeleccionado);
    if (usuario) {
        turnosSeleccionados.push(usuario);
        actualizarSelectUsuariosDisponibles();
        renderizarListaTurnos();
    }
}

function quitarParticipanteDeTurno(idUsuario) {
    if (sorteoEnCurso) return;
    turnosSeleccionados = turnosSeleccionados.filter(u => u.idUsuario !== idUsuario);
    actualizarSelectUsuariosDisponibles();
    renderizarListaTurnos();
}

function renderizarListaTurnos() {
    const ul = document.getElementById("listaTurnosAsignados");
    const btnSortear = document.getElementById("btnSortearTurnos");
    ul.innerHTML = "";

    btnSortear.disabled = turnosSeleccionados.length < 2 || sorteoEnCurso;

    if (turnosSeleccionados.length === 0) {
        ul.innerHTML = `<li class="turno-item turno-vacio">Agrega al menos 2 participantes para sortear los turnos.</li>`;
        return;
    }

    turnosSeleccionados.forEach((u, index) => {
        const li = document.createElement("li");
        li.className = "turno-item";
        li.innerHTML = `
            <span><span class="turno-item-num">${index + 1}</span>${escaparHtml(u.nombreCompleto)}</span>
            <button type="button" class="btn-quitar" onclick="quitarParticipanteDeTurno(${u.idUsuario})">Quitar</button>
        `;
        ul.appendChild(li);
    });
}

// Algoritmo Fisher-Yates para barajado imparcial
function mezclarFisherYates(arreglo) {
    for (let i = arreglo.length - 1; i > 0; i--) {
        const j = Math.floor(Math.random() * (i + 1));
        [arreglo[i], arreglo[j]] = [arreglo[j], arreglo[i]];
    }
}

function sortearTurnosAleatoriamente() {
    if (turnosSeleccionados.length < 2 || sorteoEnCurso) return;

    sorteoEnCurso = true;
    const ul = document.getElementById("listaTurnosAsignados");
    const btnSortear = document.getElementById("btnSortearTurnos");
    const btnGuardar = document.getElementById("btnGuardarGrupo");
    const estadoSorteo = document.getElementById("estadoSorteo");

    btnSortear.disabled = true;
    btnGuardar.disabled = true;
    ul.classList.add("sorteando");
    estadoSorteo.textContent = "Sorteando turnos al azar…";
    estadoSorteo.classList.remove("oculto");

    let iteraciones = 0;
    const maxIteraciones = 16; // ~1.44 segundos de efecto visual de ruleta

    const intervalo = setInterval(() => {
        mezclarFisherYates(turnosSeleccionados);
        renderizarListaTurnos();
        iteraciones++;

        if (iteraciones >= maxIteraciones) {
            clearInterval(intervalo);
            sorteoEnCurso = false;
            ul.classList.remove("sorteando");
            btnSortear.disabled = false;
            btnGuardar.disabled = false;
            estadoSorteo.textContent = "Listo: este es el orden oficial de cobro.";
            renderizarListaTurnos();
        }
    }, 90);
}

async function guardarNuevoGrupo(event) {
    event.preventDefault();
    if (sorteoEnCurso) return;

    if (turnosSeleccionados.length < 2) {
        mostrarAlerta("Debes asignar al menos 2 participantes al Pasanaku.", true);
        return;
    }

    const payload = {
        nombre: document.getElementById("grpNombre").value,
        montoCuota: parseFloat(document.getElementById("grpMonto").value),
        frecuencia: document.getElementById("grpFrecuencia").value,
        fechaInicio: document.getElementById("grpFecha").value,
        idsUsuariosOrdenados: turnosSeleccionados.map(u => u.idUsuario)
    };

    try {
        const response = await fetch(`${API_ROOT}/Pasanaku/grupos`, {
            method: "POST",
            headers: obtenerHeadersAuth(),
            body: JSON.stringify(payload)
        });

        const data = await response.json();
        if (!response.ok) throw new Error(data.mensaje || "Error al crear el Pasanaku.");

        cerrarModales();
        idGrupoActivo = data.idGrupo;
        await cargarListaDeGrupos();
        await cargarDashboard();
        mostrarAlerta(data.mensaje, false);
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

function cerrarModales() {
    ["modalUsuario", "modalGrupo", "modalPago", "modalVerComprobante",
     "modalPerfil", "modalEditarGrupo", "modalHistorial"]
        .forEach(id => document.getElementById(id).classList.add("oculto"));
}

// ==========================================
// 5. MI PERFIL: EDITAR, CAMBIAR CONTRASEÑA, BAJA
// ==========================================
async function abrirModalPerfil() {
    try {
        const perfil = await apiJson("/Usuarios/me");
        document.getElementById("formPerfil").reset();
        document.getElementById("formPassword").reset();
        document.getElementById("perfilNombre").value = perfil.nombre;
        document.getElementById("perfilApellido").value = perfil.apellido;
        document.getElementById("perfilTelefono").value = perfil.telefono;
        document.getElementById("perfilInfo").textContent =
            `${perfil.correo} · cuenta creada el ${perfil.fechaRegistro}`;
        document.getElementById("modalPerfil").classList.remove("oculto");
        cargarEstadoTelegram();
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

async function guardarPerfil(event) {
    event.preventDefault();
    const payload = {
        nombre: document.getElementById("perfilNombre").value,
        apellido: document.getElementById("perfilApellido").value,
        telefono: document.getElementById("perfilTelefono").value
    };

    try {
        const result = await apiJson("/Usuarios/me", { method: "PUT", body: JSON.stringify(payload) });
        const nombreCompleto = `${payload.nombre.trim()} ${payload.apellido.trim()}`;
        localStorage.setItem("pasanaku_usuario", nombreCompleto);
        document.getElementById("nombreUsuarioActivo").textContent = nombreCompleto;
        cerrarModales();
        mostrarAlerta(result.mensaje, false);
        await cargarDashboard();
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

async function cambiarPassword(event) {
    event.preventDefault();
    const payload = {
        passwordActual: document.getElementById("pwdActual").value,
        passwordNueva: document.getElementById("pwdNueva").value
    };

    try {
        const result = await apiJson("/Usuarios/me/password", { method: "PUT", body: JSON.stringify(payload) });
        document.getElementById("formPassword").reset();
        cerrarModales();
        mostrarAlerta(result.mensaje, false);
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

async function darDeBajaCuenta() {
    if (!confirm("¿Seguro que deseas dar de baja tu cuenta? Ya no podrás iniciar sesión.")) return;

    try {
        const result = await apiJson("/Usuarios/me", { method: "DELETE" });
        cerrarModales();
        alert(result.mensaje);
        cerrarSesion();
    } catch (error) {
        cerrarModales();
        mostrarAlerta(error.message, true);
    }
}

// ==========================================
// 6. EDITAR / CANCELAR PASANAKU (solo organizador)
// ==========================================
function abrirModalEditarGrupo() {
    if (!dashboardActual) return;
    const d = dashboardActual;

    document.getElementById("edtNombre").value = d.nombreGrupo;
    document.getElementById("edtMonto").value = d.montoCuota;
    document.getElementById("edtFrecuencia").value = d.frecuencia;
    document.getElementById("edtFecha").value = d.fechaInicioIso;

    const bloqueado = d.tienePagosVigentes || d.cicloActual > 1;
    ["edtMonto", "edtFrecuencia", "edtFecha"].forEach(id => document.getElementById(id).disabled = bloqueado);
    document.getElementById("editarGrupoAviso").textContent = bloqueado
        ? "Ya hay pagos registrados, así que solo puedes cambiar el nombre."
        : "Aún no hay pagos: puedes cambiar todos los datos.";

    document.getElementById("modalEditarGrupo").classList.remove("oculto");
}

async function guardarEdicionGrupo(event) {
    event.preventDefault();
    const payload = {
        nombre: document.getElementById("edtNombre").value,
        montoCuota: parseFloat(document.getElementById("edtMonto").value),
        frecuencia: document.getElementById("edtFrecuencia").value,
        fechaInicio: document.getElementById("edtFecha").value
    };

    try {
        const result = await apiJson(`/Pasanaku/grupo/${idGrupoActivo}`, { method: "PUT", body: JSON.stringify(payload) });
        cerrarModales();
        mostrarAlerta(result.mensaje, false);
        await cargarListaDeGrupos();
        await cargarDashboard();
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

async function cancelarGrupoActivo() {
    if (!dashboardActual) return;
    const confirmado = confirm(
        `¿Cancelar el Pasanaku "${dashboardActual.nombreGrupo}"?\n` +
        "No se borrará ningún dato, pero ya no se podrán registrar pagos ni avanzar turnos.");
    if (!confirmado) return;

    try {
        const result = await apiJson(`/Pasanaku/grupo/${idGrupoActivo}`, { method: "DELETE" });
        mostrarAlerta(result.mensaje, false);
        await cargarListaDeGrupos();
        await cargarDashboard();
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

// ==========================================
// 7. HISTORIAL DE PAGOS Y ANULACIÓN CONTROLADA
// ==========================================
async function abrirModalHistorial() {
    try {
        const pagos = await apiJson(`/Pasanaku/grupo/${idGrupoActivo}/pagos`);
        renderizarHistorial(pagos);
        document.getElementById("modalHistorial").classList.remove("oculto");
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

function renderizarHistorial(pagos) {
    const cuerpo = document.getElementById("cuerpoHistorial");
    const d = dashboardActual;
    const puedeAnular = d && d.esOrganizador && d.estadoGrupo === "Activo";

    if (pagos.length === 0) {
        cuerpo.innerHTML = `<tr><td colspan="7" class="tabla-vacia">Todavía no hay pagos registrados en este pasanaku.</td></tr>`;
        return;
    }

    cuerpo.innerHTML = pagos.map(p => {
        const anulable = puedeAnular && !p.anulado && p.ciclo === d.cicloActual;
        const estado = p.anulado
            ? `<span class="estado-pago-badge pendiente" title="${escaparHtml(p.motivoAnulacion)}">Anulado</span>
               <div class="nota-anulacion">${escaparHtml(p.motivoAnulacion)}<br>${escaparHtml(p.fechaAnulacion)} · ${escaparHtml(p.anuladoPor || "")}</div>`
            : `<span class="estado-pago-badge pagado">Vigente</span>`;

        return `
            <tr class="${p.anulado ? "fila-anulada" : ""}">
                <td>${p.ciclo}</td>
                <td>${escaparHtml(p.nombreCompleto)}</td>
                <td class="num">${bs(p.monto)}</td>
                <td>${escaparHtml(p.fechaPago)}</td>
                <td>${escaparHtml(p.registradoPor || "—")}</td>
                <td>${estado}</td>
                <td>${anulable ? `<button class="btn-quitar" onclick="anularPago(${p.idPago})">Anular</button>` : ""}</td>
            </tr>`;
    }).join("");
}

async function anularPago(idPago) {
    const motivo = prompt("Motivo de la anulación (mínimo 5 caracteres):");
    if (motivo === null) return;

    try {
        const result = await apiJson(`/Pasanaku/grupo/${idGrupoActivo}/pagos/${idPago}/anular`, {
            method: "POST",
            body: JSON.stringify({ motivo })
        });
        mostrarAlerta(result.mensaje, false);
        await cargarDashboard();
        const pagos = await apiJson(`/Pasanaku/grupo/${idGrupoActivo}/pagos`);
        renderizarHistorial(pagos);
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

let temporizadorAlerta = null;
function mostrarAlerta(mensaje, esError = false) {
    const alerta = document.getElementById("alertaMensaje");
    alerta.textContent = mensaje;
    alerta.className = `alerta ${esError ? "error" : ""}`;
    alerta.setAttribute("role", esError ? "alert" : "status");
    clearTimeout(temporizadorAlerta);
    temporizadorAlerta = setTimeout(() => alerta.classList.add("oculto"), esError ? 7000 : 4500);
}

// Cerrar ventanas con Escape o clic fuera del cuadro
document.addEventListener("keydown", e => {
    if (e.key === "Escape" && !sorteoEnCurso) cerrarModales();
});
document.addEventListener("mousedown", e => {
    if (e.target.classList && e.target.classList.contains("modal-fondo") && !sorteoEnCurso) cerrarModales();
});

// ==========================================
// 8. AVISOS POR TELEGRAM
// ==========================================
async function cargarEstadoTelegram() {
    const estado = document.getElementById("telegramEstado");
    const btnConectar = document.getElementById("btnTelegramConectar");
    const btnComprobar = document.getElementById("btnTelegramComprobar");
    const btnDesconectar = document.getElementById("btnTelegramDesconectar");
    const enlaceBox = document.getElementById("telegramEnlaceBox");
    [btnConectar, btnComprobar, btnDesconectar].forEach(b => b.classList.add("oculto"));

    try {
        const info = await apiJson("/Telegram/estado");
        if (!info.configurado) {
            estado.innerHTML = "El servidor todavía no tiene un bot configurado. Pide al administrador que lo active.";
            enlaceBox.classList.add("oculto");
            return;
        }
        if (info.vinculado) {
            estado.innerHTML = `<strong>Conectado.</strong> Te avisaremos cuando te toque pagar${info.botUsername ? ` desde <strong>@${escaparHtml(info.botUsername)}</strong>` : ""}.`;
            enlaceBox.classList.add("oculto");
            btnDesconectar.classList.remove("oculto");
        } else {
            estado.innerHTML = "Recibe un mensaje cuando empiece tu turno de pago, un día antes del vencimiento y si te atrasas.";
            btnConectar.classList.remove("oculto");
            if (!enlaceBox.classList.contains("oculto")) btnComprobar.classList.remove("oculto");
        }
    } catch (error) {
        estado.textContent = "No se pudo consultar el estado de Telegram.";
    }
}

async function vincularTelegram() {
    const btn = document.getElementById("btnTelegramConectar");
    btn.disabled = true;
    try {
        const v = await apiJson("/Telegram/vincular", { method: "POST" });
        const enlace = document.getElementById("telegramEnlace");
        enlace.classList.toggle("oculto", !v.enlace);
        if (v.enlace) {
            enlace.href = v.enlace;
            enlace.textContent = v.botUsername ? `Abrir @${v.botUsername}` : "Abrir Telegram";
            window.open(v.enlace, "_blank", "noopener");
        }
        document.getElementById("telegramCodigo").textContent = `/start ${v.codigo}`;
        document.getElementById("telegramEnlaceBox").classList.remove("oculto");
        document.getElementById("btnTelegramComprobar").classList.remove("oculto");
        btn.classList.add("oculto");
    } catch (error) {
        mostrarAlerta(error.message, true);
    } finally {
        btn.disabled = false;
    }
}

async function desvincularTelegram() {
    if (!confirm("¿Dejar de recibir avisos de pago por Telegram?")) return;
    try {
        const r = await apiJson("/Telegram/vincular", { method: "DELETE" });
        mostrarAlerta(r.mensaje, false);
        await cargarEstadoTelegram();
    } catch (error) {
        mostrarAlerta(error.message, true);
    }
}

async function enviarRecordatoriosTelegram() {
    if (!idGrupoActivo) return;
    const btn = document.getElementById("btnRecordarTelegram");
    btn.disabled = true;
    try {
        const r = await apiJson(`/Telegram/grupo/${idGrupoActivo}/recordatorios`, { method: "POST" });
        mostrarAlerta(r.mensaje, r.enviados === 0 && r.sinTelegram > 0);
    } catch (error) {
        mostrarAlerta(error.message, true);
    } finally {
        btn.disabled = false;
    }
}