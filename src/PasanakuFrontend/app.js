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
        alertaLogin.textContent = `🔒 ${mensajeBase} Tiempo de espera restante: ${formatoTiempo}.`;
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
            option.textContent = `${g.nombre} (Bs. ${g.montoCuota} - ${g.estado})`;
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

function renderizarDashboard(data) {
    dashboardActual = data;
    montoCuotaActual = data.montoCuota;
    const activo = data.estadoGrupo === "Activo";

    document.getElementById("nombreGrupo").textContent = data.nombreGrupo;
    document.getElementById("frecuenciaGrupo").textContent = `Pasanaku ${data.frecuencia}`;
    document.getElementById("fechaInicio").textContent = data.fechaInicio;
    document.getElementById("nombreOrganizador").textContent =
        data.esOrganizador ? "Tú" : (data.nombreOrganizador || "Sin asignar");
    document.getElementById("estadoGrupo").textContent = data.estadoGrupo;
    document.getElementById("accionesOrganizador").classList.toggle("oculto", !(data.esOrganizador && activo));

    document.getElementById("cicloActual").textContent = `Turno #${data.cicloActual} de ${data.totalMiembros}`;
    document.getElementById("montoCuota").textContent = `Bs. ${data.montoCuota.toFixed(2)}`;
    document.getElementById("pozoTotal").textContent = `Bs. ${data.pozoTotal.toFixed(2)}`;
    document.getElementById("progresoRecaudacion").textContent =
        `Recaudado en este turno: Bs. ${data.montoRecaudadoCiclo.toFixed(2)}`;

    const btnAvanzar = document.getElementById("btnAvanzarTurno");
    if (data.estadoGrupo === "Finalizado") {
        document.getElementById("nombreReceptor").textContent = "¡Pasanaku Completado!";
        document.getElementById("detalleReceptor").textContent = "Todos los participantes recibieron su pozo.";
    } else if (data.estadoGrupo === "Cancelado") {
        document.getElementById("nombreReceptor").textContent = "Pasanaku Cancelado";
        document.getElementById("detalleReceptor").textContent = "El organizador canceló este Pasanaku. El historial se conserva.";
    } else if (data.receptorActual) {
        document.getElementById("nombreReceptor").textContent = data.receptorActual.nombreCompleto;
        document.getElementById("detalleReceptor").textContent =
            `Teléfono: ${data.receptorActual.telefono} | Recibe el Pozo en el Turno #${data.receptorActual.turnoCobro}`;
    }

    const pagadosCount = data.miembros.filter(m => m.pagoCicloActual).length;
    const porcentaje = data.totalMiembros > 0 ? (pagadosCount / data.totalMiembros) * 100 : 0;
    document.getElementById("barraProgreso").style.width = `${porcentaje}%`;
    document.getElementById("contadorPagos").textContent = `${pagadosCount}/${data.totalMiembros} Pagados`;

    // Solo el organizador entrega el pozo y cierra el turno
    btnAvanzar.classList.toggle("oculto", !data.esOrganizador);
    btnAvanzar.disabled = (pagadosCount < data.totalMiembros) || !activo;

    const contenedor = document.getElementById("listaMiembros");
    contenedor.innerHTML = "";

    data.miembros.forEach(miembro => {
        const esTurnoActual = miembro.turnoCobro === data.cicloActual && activo;
        // El organizador registra cualquier pago; cada participante solo el suyo
        const puedePagar = data.esOrganizador || miembro.idUsuario === data.idUsuarioSesion;
        const card = document.createElement("article");
        card.className = `card miembro-card ${esTurnoActual ? "es-receptor" : ""}`;

        const nombreHtml = escaparHtml(miembro.nombreCompleto);
        const nombreAtributo = escaparHtml(JSON.stringify(miembro.nombreCompleto));
        const urlAtributo = escaparHtml(JSON.stringify(miembro.comprobanteUrl || ""));
        const botonComprobante = (miembro.pagoCicloActual && miembro.comprobanteUrl)
            ? `<button class="btn-comprobante" onclick="verComprobante(${urlAtributo}, ${nombreAtributo})">
                   📎 Ver Comprobante
               </button>`
            : "";

        let textoBoton = `Registrar Pago (Bs. ${data.montoCuota})`;
        if (miembro.pagoCicloActual) textoBoton = "✓ Aporte Registrado";
        else if (!puedePagar) textoBoton = "Pago pendiente";

        card.innerHTML = `
            <div>
                <div class="miembro-top">
                    <span class="turno-numero">Turno #${miembro.turnoCobro}</span>
                    <span class="estado-pago-badge ${miembro.pagoCicloActual ? 'pagado' : 'pendiente'}">
                        ${miembro.pagoCicloActual ? 'Cuota Pagada' : 'Pago Pendiente'}
                    </span>
                </div>
                <h4 style="margin-top: 0.75rem; font-size: 1.08rem;">
                    ${nombreHtml} ${esTurnoActual ? '★' : ''}
                </h4>
                <p style="font-size: 0.85rem; color: #475569;">Tel: ${escaparHtml(miembro.telefono)}</p>
                <p style="font-size: 0.8rem; color: #64748b; margin-top: 0.25rem;">
                    Estado de pozo: <strong>${escaparHtml(miembro.estadoCobro)}</strong>
                </p>
                ${miembro.fechaPagoCicloActual
                    ? `<p style="font-size: 0.75rem; color: #059669; margin-top: 0.25rem;">Pagado el: ${escaparHtml(miembro.fechaPagoCicloActual)}</p>`
                    : ''}
            </div>
            <div>
                <button
                    class="btn-pagar"
                    ${miembro.pagoCicloActual || !activo || !puedePagar ? "disabled" : ""}
                    onclick="abrirModalPago(${miembro.idUsuario}, ${nombreAtributo})">
                    ${textoBoton}
                </button>
                ${botonComprobante}
            </div>
        `;
        contenedor.appendChild(card);
    });
}

// ==========================================
// 3. PAGOS CON COMPROBANTE Y VISOR
// ==========================================
function abrirModalPago(idUsuario, nombreCompleto) {
    document.getElementById("formRegistrarPago").reset();
    document.getElementById("pagoIdUsuario").value = idUsuario;
    document.getElementById("pagoInfoParticipante").textContent =
        `Participante: ${nombreCompleto} | Monto de cuota: Bs. ${montoCuotaActual.toFixed(2)}`;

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
        pdfBadge.textContent = `📄 PDF seleccionado: ${archivo.name}`;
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
    btn.textContent = "Subiendo comprobante...";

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
        btn.textContent = "Confirmar Pago";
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
        ul.innerHTML = `<li class="turno-item" style="color:#64748b;">Aún no has asignado participantes a los turnos.</li>`;
        return;
    }

    turnosSeleccionados.forEach((u, index) => {
        const li = document.createElement("li");
        li.className = "turno-item";
        li.innerHTML = `
            <span><strong>Turno #${index + 1}:</strong> ${escaparHtml(u.nombreCompleto)}</span>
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
    estadoSorteo.textContent = "🎲 Sorteando turnos de forma aleatoria...";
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
            estadoSorteo.textContent = "✓ ¡Sorteo finalizado! Este es el nuevo orden oficial de cobro.";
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
            `Correo: ${perfil.correo} | Registrado: ${perfil.fechaRegistro}`;
        document.getElementById("modalPerfil").classList.remove("oculto");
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
        ? "Este Pasanaku ya tiene pagos registrados: solo puedes cambiar el nombre."
        : "Aún no hay pagos registrados: puedes cambiar todos los datos.";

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
        cuerpo.innerHTML = `<tr><td colspan="7" class="tabla-vacia">Aún no hay pagos registrados.</td></tr>`;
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
                <td>#${p.ciclo}</td>
                <td>${escaparHtml(p.nombreCompleto)}</td>
                <td>Bs. ${p.monto.toFixed(2)}</td>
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

function mostrarAlerta(mensaje, esError = false) {
    const alerta = document.getElementById("alertaMensaje");
    alerta.textContent = mensaje;
    alerta.className = `alerta ${esError ? "error" : ""}`;
    setTimeout(() => {
        alerta.classList.add("oculto");
    }, 4500);
}