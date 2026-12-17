import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { Modal } from "../components/Modal";
import { ReportGrid, exportarCsv, columnasPdf, filasTexto, type ColumnaInforme } from "../components/ReportGrid";

type Row = Record<string, unknown>;
type Filtro = "rango" | "dia" | "anio" | "ninguno" | "abc" | "extracto";
interface Resp extends Record<string, unknown> { desde?: string; hasta?: string; }

interface DefInforme {
  clave: string; etiqueta: string; categoria: string; ruta: string; filtro: Filtro;
  columnas: ColumnaInforme[]; extraer: (dto: Resp) => Row[]; totales?: boolean;
}

const MESES = ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"];
const col = (clave: string, titulo: string, tipo?: ColumnaInforme["tipo"]): ColumnaInforme => ({ clave, titulo, tipo });
const lista = (dto: Resp, campo: string): Row[] => (Array.isArray(dto[campo]) ? (dto[campo] as Row[]) : []);

const CATALOGO: DefInforme[] = [
  { clave: "ventas-cliente", etiqueta: "Ventas por cliente", categoria: "Comercial", ruta: "/informes/ventas-cliente", filtro: "rango",
    columnas: [col("cliente", "Cliente"), col("numFacturas", "Facturas", "numero"), col("base", "Base", "moneda"), col("cuota", "IVA", "moneda"), col("total", "Total", "moneda")],
    extraer: (d) => lista(d, "clientes") },
  { clave: "ventas-articulo", etiqueta: "Ventas por artículo", categoria: "Comercial", ruta: "/informes/ventas-articulo", filtro: "rango",
    columnas: [col("descripcion", "Artículo"), col("unidades", "Unidades", "numero"), col("ingresos", "Ingresos", "moneda"), col("coste", "Coste", "moneda"), col("margen", "Margen", "moneda")],
    extraer: (d) => lista(d, "articulos") },
  { clave: "margen-cliente", etiqueta: "Margen por cliente", categoria: "Comercial", ruta: "/informes/margen-cliente", filtro: "rango",
    columnas: [col("cliente", "Cliente"), col("ingresos", "Ingresos", "moneda"), col("coste", "Coste", "moneda"), col("margen", "Margen", "moneda"), col("margenPorcentaje", "Margen %", "porcentaje")],
    extraer: (d) => lista(d, "clientes") },
  { clave: "margen-comercial", etiqueta: "Margen por comercial", categoria: "Comercial", ruta: "/informes/margen-comercial", filtro: "rango",
    columnas: [col("comercial", "Comercial"), col("ingresos", "Ingresos", "moneda"), col("coste", "Coste", "moneda"), col("margen", "Margen", "moneda"), col("margenPorcentaje", "Margen %", "porcentaje")],
    extraer: (d) => lista(d, "comerciales") },
  { clave: "comisiones", etiqueta: "Comisiones de comerciales", categoria: "Comercial", ruta: "/informes/comisiones", filtro: "rango",
    columnas: [col("comercial", "Comercial"), col("comisionPorcentaje", "% Com.", "porcentaje"), col("numFacturas", "Facturas", "numero"), col("baseFacturada", "Base facturada", "moneda"), col("comision", "Comisión", "moneda")],
    extraer: (d) => lista(d, "comerciales") },
  { clave: "abc", etiqueta: "Análisis ABC (Pareto)", categoria: "Comercial", ruta: "/informes/abc", filtro: "abc",
    columnas: [col("nombre", "Elemento"), col("clase", "Clase"), col("importe", "Importe", "moneda"), col("porcentajeIndividual", "% indiv.", "porcentaje"), col("porcentajeAcumulado", "% acum.", "porcentaje")],
    extraer: (d) => lista(d, "items"), totales: false },
  { clave: "comparativa-interanual", etiqueta: "Comparativa interanual", categoria: "Comercial", ruta: "/informes/comparativa-interanual", filtro: "anio",
    columnas: [col("mesNombre", "Mes"), col("ventasActual", "Año actual", "moneda"), col("ventasAnterior", "Año anterior", "moneda"), col("variacion", "Variación", "moneda"), col("variacionPorcentaje", "% var.", "porcentaje")],
    extraer: (d) => lista(d, "meses").map((m) => ({ ...m, mesNombre: MESES[Number(m.mes) - 1] ?? m.mes })) },
  { clave: "compras-proveedor", etiqueta: "Compras por proveedor", categoria: "Compras", ruta: "/informes/compras-proveedor", filtro: "rango",
    columnas: [col("proveedor", "Proveedor"), col("numGastos", "Gastos", "numero"), col("base", "Base", "moneda"), col("total", "Total", "moneda")],
    extraer: (d) => lista(d, "proveedores") },
  { clave: "beneficio", etiqueta: "Beneficio del periodo", categoria: "Resultados", ruta: "/informes/beneficio", filtro: "rango",
    columnas: [col("descripcion", "Artículo"), col("cantidad", "Cantidad", "numero"), col("ingresos", "Ingresos", "moneda"), col("coste", "Coste", "moneda"), col("margen", "Margen", "moneda")],
    extraer: (d) => lista(d, "porProducto") },
  { clave: "periodo-medio", etiqueta: "Periodo medio de cobro/pago", categoria: "Resultados", ruta: "/informes/periodo-medio", filtro: "rango",
    columnas: [col("ventas", "Ventas", "moneda"), col("diasCobro", "Días cobro (DSO)", "numero"), col("compras", "Compras", "moneda"), col("diasPago", "Días pago (DPO)", "numero"), col("cicloCaja", "Ciclo de caja", "numero")],
    extraer: (d) => [d], totales: false },
  { clave: "rotacion-stock", etiqueta: "Rotación de stock", categoria: "Inventario", ruta: "/informes/rotacion-stock", filtro: "rango",
    columnas: [col("nombre", "Artículo"), col("unidadesVendidas", "Uds. vendidas", "numero"), col("stockActual", "Stock actual", "numero"), col("rotacion", "Rotación", "numero"), col("diasCobertura", "Días cobertura", "numero")],
    extraer: (d) => lista(d, "articulos"), totales: false },
  { clave: "aging-cartera", etiqueta: "Aging de cartera", categoria: "Tesorería", ruta: "/informes/aging-cartera", filtro: "ninguno",
    columnas: [col("tramo", "Tramo"), col("numDocumentos", "Documentos", "numero"), col("importe", "Importe", "moneda")],
    extraer: (d) => lista(d, "tramos") },
  { clave: "cierre-caja", etiqueta: "Cierre de caja (diario)", categoria: "Tesorería", ruta: "/informes/cierre-caja", filtro: "dia",
    columnas: [col("metodo", "Método"), col("numero", "Operaciones", "numero"), col("importe", "Importe", "moneda")],
    extraer: (d) => lista(d, "cobrosPorMetodo") },
  { clave: "extracto-tercero", etiqueta: "Extracto de tercero", categoria: "Tesorería", ruta: "/informes/extracto-tercero", filtro: "extracto",
    columnas: [col("fecha", "Fecha", "fecha"), col("documento", "Documento"), col("total", "Total", "moneda"), col("liquidado", "Liquidado", "moneda"), col("pendiente", "Pendiente", "moneda"), col("estado", "Estado")],
    extraer: (d) => lista(d, "lineas") },
];

const CATEGORIAS = [...new Set(CATALOGO.map((d) => d.categoria))];
const anioActual = new Date().getFullYear();
const hoy = () => new Date().toISOString().slice(0, 10);
const inicioAnio = () => `${anioActual}-01-01`;

interface Filtros { desde: string; hasta: string; dia: string; anio: string; dimension: string; tipoTercero: string; terceroId: string; }
const filtrosIniciales = (): Filtros => ({ desde: inicioAnio(), hasta: hoy(), dia: hoy(), anio: String(anioActual), dimension: "clientes", tipoTercero: "Cliente", terceroId: "" });

interface Tercero { id: string; nombre: string; }
interface Vista { id: string; pantalla: string; nombre: string; configuracionJson: string; compartida: boolean; predeterminada: boolean; mia: boolean; }

async function descargarPdf(body: unknown, nombre: string) {
  const token = sesion.token;
  const resp = await fetch("/informes/pdf", { method: "POST", headers: { "Content-Type": "application/json", ...(token ? { Authorization: "Bearer " + token } : {}) }, body: JSON.stringify(body) });
  if (!resp.ok) throw new Error(`No se pudo generar el PDF (HTTP ${resp.status}).`);
  const blob = await resp.blob();
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url; a.download = nombre;
  document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(url);
}

export function Informes() {
  const toast = useToast();
  const [claveSel, setClaveSel] = useState("ventas-cliente");
  const [filtros, setFiltros] = useState<Filtros>(filtrosIniciales());
  const [dto, setDto] = useState<Resp | null>(null);
  const [filas, setFilas] = useState<Row[] | null>(null);
  const [cargando, setCargando] = useState(false);
  const [error, setError] = useState("");
  const [clientes, setClientes] = useState<Tercero[]>([]);
  const [proveedores, setProveedores] = useState<Tercero[]>([]);
  const [vistas, setVistas] = useState<Vista[]>([]);
  const [guardarVista, setGuardarVista] = useState(false);
  const [vistaForm, setVistaForm] = useState({ nombre: "", compartir: false });
  const [enviar, setEnviar] = useState(false);
  const [emailForm, setEmailForm] = useState({ email: "", asunto: "", cuerpo: "" });

  const def = useMemo(() => CATALOGO.find((d) => d.clave === claveSel)!, [claveSel]);

  useEffect(() => {
    api.get<Tercero[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<Tercero[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
  }, []);

  const cargarVistas = useCallback(() => {
    api.get<Vista[]>(`/informes/vistas?pantalla=${claveSel}`).then(setVistas).catch(() => setVistas([]));
  }, [claveSel]);
  useEffect(() => { cargarVistas(); setDto(null); setFilas(null); setError(""); }, [cargarVistas]);

  function construirQuery(): string {
    const q = new URLSearchParams();
    if (def.filtro === "rango" || def.filtro === "abc" || def.filtro === "extracto") { q.set("desde", filtros.desde); q.set("hasta", filtros.hasta); }
    if (def.filtro === "dia") q.set("dia", filtros.dia);
    if (def.filtro === "anio") q.set("anio", String(Number(filtros.anio) || anioActual));
    if (def.filtro === "abc") q.set("dimension", filtros.dimension);
    if (def.filtro === "extracto") { q.set("tipo", filtros.tipoTercero); q.set("terceroId", filtros.terceroId); }
    const s = q.toString();
    return s ? `?${s}` : "";
  }

  const generar = useCallback(async () => {
    if (def.filtro === "extracto" && !filtros.terceroId) { toast("Selecciona un tercero.", "err"); return; }
    setCargando(true); setError("");
    try {
      const r = await api.get<Resp>(`${def.ruta}${construirQuery()}`);
      setDto(r); setFilas(def.extraer(r));
    } catch (e) {
      setError((e as Error).message); setDto(null); setFilas(null);
    } finally {
      setCargando(false);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [def, filtros]);

  const subtitulo = useMemo(() => {
    if (!dto) return "";
    if (dto.desde && dto.hasta) return `Del ${dto.desde} al ${dto.hasta}`;
    if (def.filtro === "dia") return `Día ${filtros.dia}`;
    if (def.filtro === "anio") return `Ejercicio ${filtros.anio}`;
    return "";
  }, [dto, def, filtros]);

  async function hacerPdf() {
    if (!filas) return;
    const body = { titulo: def.etiqueta, subtitulo, columnas: columnasPdf(def.columnas), filas: filasTexto(def.columnas, filas) };
    await descargarPdf(body, `${def.clave}.pdf`).catch((e: Error) => toast(e.message, "err"));
  }
  async function hacerEnviar() {
    if (!filas) return;
    const informe = { titulo: def.etiqueta, subtitulo, columnas: columnasPdf(def.columnas), filas: filasTexto(def.columnas, filas) };
    const r = await api.post("/informes/pdf/email", { email: emailForm.email.trim(), asunto: emailForm.asunto.trim() || null, cuerpo: emailForm.cuerpo.trim() || null, informe })
      .then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (!r) return;
    setEnviar(false); setEmailForm({ email: "", asunto: "", cuerpo: "" });
    toast("Informe enviado por correo.", "ok");
  }
  async function hacerGuardarVista() {
    const r = await api.post("/informes/vistas", { pantalla: claveSel, nombre: vistaForm.nombre.trim(), configuracion: JSON.stringify(filtros), compartir: vistaForm.compartir, predeterminada: false })
      .then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (!r) return;
    setGuardarVista(false); setVistaForm({ nombre: "", compartir: false });
    toast("Vista guardada.", "ok"); cargarVistas();
  }
  function aplicarVista(v: Vista) {
    try {
      const cfg = JSON.parse(v.configuracionJson) as Partial<Filtros>;
      setFiltros({ ...filtrosIniciales(), ...cfg });
      toast(`Vista «${v.nombre}» aplicada. Pulsa Generar.`, "ok");
    } catch { toast("La vista no se pudo leer.", "err"); }
  }
  async function borrarVista(v: Vista) {
    await api.del(`/informes/vistas/${v.id}`).catch((e: Error) => toast(e.message, "err"));
    toast("Vista eliminada.", "ok"); cargarVistas();
  }

  const tercerosDisp = filtros.tipoTercero === "Proveedor" ? proveedores : clientes;

  return (
    <div style={{ display: "grid", gridTemplateColumns: "230px 1fr", gap: 20, alignItems: "start" }}>
      <aside style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: 10, position: "sticky", top: 0 }}>
        <h2 style={{ fontSize: 14, margin: "4px 8px 10px", color: "var(--muted)" }}>Informes</h2>
        {CATEGORIAS.map((cat) => (
          <div key={cat} style={{ marginBottom: 10 }}>
            <div className="muted" style={{ fontSize: 11, textTransform: "uppercase", letterSpacing: ".04em", padding: "4px 8px" }}>{cat}</div>
            {CATALOGO.filter((d) => d.categoria === cat).map((d) => (
              <button key={d.clave} onClick={() => setClaveSel(d.clave)}
                style={{ display: "block", width: "100%", textAlign: "left", font: "inherit", fontSize: 13, padding: "7px 8px", borderRadius: 8, border: "none", cursor: "pointer", background: d.clave === claveSel ? "var(--brand1)" : "transparent", color: d.clave === claveSel ? "#05240f" : "inherit", fontWeight: d.clave === claveSel ? 600 : 400 }}>
                {d.etiqueta}
              </button>
            ))}
          </div>
        ))}
      </aside>

      <main style={{ minWidth: 0 }}>
        <h1 style={{ marginTop: 0 }}>{def.etiqueta}</h1>

        <div style={{ display: "flex", gap: 12, alignItems: "flex-end", flexWrap: "wrap", marginBottom: 12 }}>
          {(def.filtro === "rango" || def.filtro === "abc" || def.filtro === "extracto") && <>
            <div><label htmlFor="inf_d">Desde</label><input id="inf_d" type="date" value={filtros.desde} onChange={(e) => setFiltros({ ...filtros, desde: e.target.value })} /></div>
            <div><label htmlFor="inf_h">Hasta</label><input id="inf_h" type="date" value={filtros.hasta} onChange={(e) => setFiltros({ ...filtros, hasta: e.target.value })} /></div>
          </>}
          {def.filtro === "dia" && <div><label htmlFor="inf_dia">Día</label><input id="inf_dia" type="date" value={filtros.dia} onChange={(e) => setFiltros({ ...filtros, dia: e.target.value })} /></div>}
          {def.filtro === "anio" && <div><label htmlFor="inf_a">Ejercicio</label><input id="inf_a" type="number" style={{ width: 110 }} value={filtros.anio} onChange={(e) => setFiltros({ ...filtros, anio: e.target.value })} /></div>}
          {def.filtro === "abc" && <div><label htmlFor="inf_dim">Dimensión</label><select id="inf_dim" value={filtros.dimension} onChange={(e) => setFiltros({ ...filtros, dimension: e.target.value })}><option value="clientes">Clientes</option><option value="articulos">Artículos</option></select></div>}
          {def.filtro === "extracto" && <>
            <div><label htmlFor="inf_tt">Tipo</label><select id="inf_tt" value={filtros.tipoTercero} onChange={(e) => setFiltros({ ...filtros, tipoTercero: e.target.value, terceroId: "" })}><option value="Cliente">Cliente</option><option value="Proveedor">Proveedor</option></select></div>
            <div><label htmlFor="inf_ter">Tercero</label><select id="inf_ter" value={filtros.terceroId} onChange={(e) => setFiltros({ ...filtros, terceroId: e.target.value })}><option value="">— Selecciona —</option>{tercerosDisp.map((t) => (<option key={t.id} value={t.id}>{t.nombre}</option>))}</select></div>
          </>}
          <button className="btn" onClick={generar} disabled={cargando}>{cargando ? "Generando…" : "Generar"}</button>
        </div>

        {vistas.length > 0 && (
          <div style={{ display: "flex", gap: 6, flexWrap: "wrap", alignItems: "center", marginBottom: 12 }}>
            <span className="muted" style={{ fontSize: 12 }}>Vistas:</span>
            {vistas.map((v) => (
              <span key={v.id} style={{ display: "inline-flex", alignItems: "center", gap: 4, border: "1px solid var(--line)", borderRadius: 999, padding: "2px 4px 2px 10px", fontSize: 12 }}>
                <button onClick={() => aplicarVista(v)} style={{ border: "none", background: "none", cursor: "pointer", font: "inherit" }}>{v.nombre}{v.compartida && " ·compartida"}</button>
                {v.mia && <button onClick={() => borrarVista(v)} aria-label={`Eliminar vista ${v.nombre}`} style={{ border: "none", background: "none", cursor: "pointer", color: "var(--muted)" }}>✕</button>}
              </span>
            ))}
          </div>
        )}

        {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
        {subtitulo && filas && <p className="muted" style={{ marginTop: 0 }}>{subtitulo}</p>}

        {filas && (
          <>
            <div style={{ display: "flex", justifyContent: "flex-end", gap: 8, marginBottom: 10, flexWrap: "wrap" }}>
              <button className="btn small secondary" onClick={() => exportarCsv(def.clave, def.columnas, filas)} disabled={filas.length === 0}>CSV</button>
              <button className="btn small secondary" onClick={hacerPdf} disabled={filas.length === 0}>PDF</button>
              <button className="btn small secondary" onClick={() => { setEmailForm({ email: "", asunto: def.etiqueta, cuerpo: "" }); setEnviar(true); }} disabled={filas.length === 0}>Enviar por correo</button>
              <button className="btn small" onClick={() => { setVistaForm({ nombre: "", compartir: false }); setGuardarVista(true); }}>Guardar vista</button>
            </div>
            <ReportGrid columnas={def.columnas} filas={filas} mostrarTotales={def.totales !== false} />
          </>
        )}
        {!filas && !error && !cargando && <p className="muted">Elige los filtros y pulsa «Generar».</p>}
      </main>

      {guardarVista && (
        <Modal titulo="Guardar vista" onGuardar={hacerGuardarVista} onCerrar={() => setGuardarVista(false)} textoGuardar="Guardar">
          <label htmlFor="vi_nom">Nombre</label>
          <input id="vi_nom" value={vistaForm.nombre} onChange={(e) => setVistaForm({ ...vistaForm, nombre: e.target.value })} placeholder="Ventas Q1" />
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 10 }}>
            <input type="checkbox" checked={vistaForm.compartir} onChange={(e) => setVistaForm({ ...vistaForm, compartir: e.target.checked })} /> Compartir con toda la empresa
          </label>
          <p className="muted" style={{ fontSize: 12, marginBottom: 0 }}>Guarda los filtros actuales de «{def.etiqueta}».</p>
        </Modal>
      )}

      {enviar && (
        <Modal titulo="Enviar informe por correo" onGuardar={hacerEnviar} onCerrar={() => setEnviar(false)} textoGuardar="Enviar">
          <label htmlFor="em_to">Correo destinatario</label>
          <input id="em_to" type="email" value={emailForm.email} onChange={(e) => setEmailForm({ ...emailForm, email: e.target.value })} />
          <label htmlFor="em_as">Asunto</label>
          <input id="em_as" value={emailForm.asunto} onChange={(e) => setEmailForm({ ...emailForm, asunto: e.target.value })} />
          <label htmlFor="em_cu">Mensaje</label>
          <textarea id="em_cu" rows={4} value={emailForm.cuerpo} onChange={(e) => setEmailForm({ ...emailForm, cuerpo: e.target.value })} style={{ width: "100%", resize: "vertical" }} />
        </Modal>
      )}
    </div>
  );
}
