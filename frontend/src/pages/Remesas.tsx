import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha, cantidad } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { etiquetaMedio, type MedioPago } from "../lib/formasPago";
import { hoyIso } from "../lib/hoy";
import { useConsulta } from "../lib/ruta";

/** Un vencimiento de cobro que se puede remesar (o que ya va en una remesa). */
interface Vencimiento {
  tipo: string; documentoId: string; numero: number; totalPlazos: number; referencia: string; clienteNombre: string;
  fechaVencimiento: string; pendiente: number; domiciliable: boolean; motivo: string | null; remesaId: string | null; remesaNumero: number | null;
  /** Mandato con el que se domiciliaría (SEPA): referencia, esquema (CORE/B2B) y secuencia del siguiente adeudo. */
  mandatoReferencia?: string | null; esquema?: string | null; secuencia?: string | null; iban?: string | null;
  /** Banco propio por el que se le cobra en esta empresa (sus condiciones), si lo tiene fijado. */
  bancoPropioId?: string | null; bancoPropio?: string | null;
}
/** Cuenta bancaria de la empresa en la que se puede abonar la remesa. */
interface BancoPropio { id: string; alias: string; iban: string; banco: string | null; predeterminada: boolean; activa: boolean; }
/**
 * Un gasto con pago pendiente (se paga entero; «vence» es su primer plazo pendiente), con la cuenta del proveedor a la que
 * se le pagaría y si se puede pagar desde el banco de cargo elegido: «motivo» si no (pagos bloqueados o se le paga desde
 * otro banco propio, o su medio no sale en un fichero: recibo domiciliado, pagaré, efectivo…), «motivoTransferencia» si no va
 * por transferencia (sin cuenta SEPA válida o se le paga por confirming) y «motivoConfirming» si no va por confirming (se le
 * paga por transferencia). «medio» es el de la forma de pago del gasto o, si no la dice, el habitual del proveedor.
 */
interface GastoPagable {
  gastoId: string; concepto: string; numeroFacturaProveedor: string | null; proveedorId: string | null; proveedorNombre: string;
  fechaGasto: string; vence: string; plazosPendientes: number; totalPlazos: number; vencido: boolean; pendiente: number;
  iban: string | null; titular: string | null; bancoPagoId: string | null; bancoPago: string | null;
  pagable: boolean; motivo: string | null; transferible: boolean; motivoTransferencia: string | null; bloqueado?: boolean;
  confirmable?: boolean; motivoConfirming?: string | null; medio?: MedioPago; formaPago?: string | null;
}

/** Medios que no salen en ningún fichero de pago (el gasto no es pagable por ellos). */
const SIN_FICHERO: MedioPago[] = ["Domiciliacion", "Efectivo", "Tarjeta", "Cheque", "Pagare", "Compensacion"];

/** «se cobra por transferencia (forma de pago «X»), no con recibo domiciliado.» → «Se cobra por transferencia». */
function situacionCobro(motivo: string | null): string {
  const m = /^se cobra por ([^(]+?) \(/.exec(motivo ?? "");
  return m ? `Se cobra por ${m[1]}` : "Sin domiciliación";
}
interface LineaRemesa {
  id: string; descripcion: string; clienteNombre: string; fechaVencimiento: string; fechaCargo: string; importe: number;
  identificadorAdeudo: string; estado: string; movimientoId: string | null; motivoDevolucion: string | null;
  mandatoReferencia?: string | null; iban?: string | null; secuencia?: string | null;
}
interface Remesa {
  id: string; numero: number; formato: string; esquema: string; secuencia: string; estado: string; nombreArchivo: string; creadoEn: string;
  fechaCargo: string | null; fechaCobro: string | null; numeroAdeudos: number; devueltos: number; total: number; motivoAnulacion: string | null;
  lineas?: LineaRemesa[] | null;
  cuentaBancariaId?: string | null; ibanAbono?: string | null;
}

interface Fichero { fichero: string; nombreArchivo: string; numero: number; total: number; omitidos: string[]; ibanCargo?: string | null; }

type Pestana = "adeudos" | "remesas" | "pagos";

const claveVenc = (v: Vencimiento) => `${v.tipo}:${v.documentoId}:${v.numero}`;
const seleccionable = (v: Vencimiento) => v.domiciliable && v.remesaNumero == null;
/** En una remesa SEPA de un esquema concreto solo entran los adeudos con mandato de ese esquema. */
const delEsquema = (v: Vencimiento, esquema: string) => esquema === "" || !v.esquema || v.esquema === esquema;

function descargar(nombre: string, contenido: string) {
  const blob = new Blob([contenido], { type: "application/octet-stream" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = nombre;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

function estadoRemesa(e: string) {
  if (e === "Cobrada") return <span className="pill ok">Cobrada</span>;
  if (e === "Anulada") return <span className="pill err">Anulada</span>;
  return <span className="pill wait">Generada</span>;
}

function estadoLinea(e: string) {
  if (e === "Devuelta") return <span className="pill err">Devuelto</span>;
  if (e === "Anulada") return <span className="pill">Anulado</span>;
  return <span className="pill ok">Incluido</span>;
}

export function Remesas() {
  const toast = useToast();
  const [pestana, setPestana] = useState<Pestana>("adeudos");

  // Adeudos: vencimientos de cobro.
  const [vencimientos, setVencimientos] = useState<Vencimiento[] | null>(null);
  const [hasta, setHasta] = useState("");
  // Remesas generadas.
  const [remesas, setRemesas] = useState<Remesa[] | null>(null);
  const [detalle, setDetalle] = useState<Remesa | null>(null);
  const [devolviendo, setDevolviendo] = useState<string | null>(null);
  const [motivo, setMotivo] = useState("");
  const [fechaAbono, setFechaAbono] = useState("");
  // Pagos (gastos).
  const [gastos, setGastos] = useState<GastoPagable[] | null>(null);

  const [sel, setSel] = useState<Set<string>>(new Set());
  const [fechaOp, setFechaOp] = useState(hoyIso());
  const [formato, setFormato] = useState("sepa");
  // Esquema de la remesa SEPA: vacío = automático (B2B solo si todos los adeudos lo son).
  const [esquema, setEsquema] = useState("");
  const [bancos, setBancos] = useState<BancoPropio[]>([]);
  // Banco propio en el que se abonan los adeudos: el predeterminado de la empresa hasta que se elija otro.
  const [bancoAbono, setBancoAbono] = useState<string | null>(null);
  // Banco propio desde el que se pagan los gastos (ordenante): también el predeterminado hasta que se elija otro.
  const [bancoCargo, setBancoCargo] = useState<string | null>(null);
  const [resultado, setResultado] = useState<Fichero | null>(null);
  const [error, setError] = useState("");

  const cargarVencimientos = useCallback(() => {
    const q = new URLSearchParams({ formato: formato === "cuaderno19" ? "Cuaderno19" : "SepaXml" });
    if (hasta) q.set("hasta", hasta);
    if (bancoAbono === null) return;
    if (bancoAbono) q.set("cuenta", bancoAbono);
    api.get<Vencimiento[]>(`/tesoreria/remesas/vencimientos?${q.toString()}`).then(setVencimientos).catch((e: Error) => setError(e.message));
  }, [formato, hasta, bancoAbono]);

  const cargarRemesas = useCallback(() => {
    api.get<Remesa[]>("/tesoreria/remesas").then(setRemesas).catch((e: Error) => setError(e.message));
  }, []);

  const cargarPagos = useCallback(() => {
    if (bancoCargo === null) return;
    const q = new URLSearchParams();
    if (bancoCargo) q.set("cuenta", bancoCargo);
    if (hasta) q.set("hasta", hasta);
    const qs = q.toString();
    api.get<GastoPagable[]>(`/tesoreria/pagos/pendientes${qs ? `?${qs}` : ""}`).then(setGastos).catch((e: Error) => setError(e.message));
  }, [bancoCargo, hasta]);

  useEffect(() => {
    api.get<BancoPropio[]>("/tesoreria/cuentas-bancarias/opciones")
      .then((b) => {
        const activos = (b ?? []).filter((x) => x.activa);
        setBancos(activos);
        const predeterminado = activos.find((x) => x.predeterminada)?.id ?? "";
        setBancoAbono((actual) => actual ?? predeterminado);
        setBancoCargo((actual) => actual ?? predeterminado);
      })
      .catch(() => { setBancoAbono((actual) => actual ?? ""); setBancoCargo((actual) => actual ?? ""); });
  }, []);
  useEffect(() => { cargarVencimientos(); }, [cargarVencimientos]);
  useEffect(() => { cargarRemesas(); }, [cargarRemesas]);
  useEffect(() => { cargarPagos(); }, [cargarPagos]);

  // Al cambiar de pestaña se limpia la selección y el formato vuelve al de esa pestaña.
  useEffect(() => {
    setSel(new Set());
    setResultado(null);
    setError("");
    if (pestana === "adeudos") setFormato("sepa");
    if (pestana === "pagos") setFormato("transferencia");
  }, [pestana]);

  const esquemaRemesa = formato === "sepa" ? esquema : "";
  const libreEn = useCallback((v: Vencimiento) => seleccionable(v) && delEsquema(v, esquemaRemesa), [esquemaRemesa]);
  const elegibles = useMemo(() => (vencimientos ?? []).filter(libreEn), [vencimientos, libreEn]);
  // Un gasto se puede pagar en el fichero si es pagable desde ese banco y, en transferencia, si el proveedor tiene cuenta SEPA.
  const pagableEn = useCallback(
    (g: GastoPagable) => g.pagable && (formato === "transferencia" ? g.transferible : g.confirmable !== false),
    [formato],
  );
  const gastosLibres = useMemo(() => (gastos ?? []).filter(pagableEn), [gastos, pagableEn]);
  const totalSel = useMemo(() => (pestana === "adeudos"
    ? (vencimientos ?? []).filter((v) => sel.has(claveVenc(v))).reduce((s, v) => s + v.pendiente, 0)
    : (gastos ?? []).filter((g) => sel.has(g.gastoId)).reduce((s, g) => s + g.pendiente, 0)), [pestana, vencimientos, gastos, sel]);

  function alternar(id: string) {
    setSel((prev) => { const n = new Set(prev); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  }
  function todos() {
    const ids = pestana === "adeudos" ? elegibles.map(claveVenc) : gastosLibres.map((g) => g.gastoId);
    setSel((prev) => (prev.size === ids.length ? new Set() : new Set(ids)));
  }

  async function generar() {
    setError("");
    if (sel.size === 0) return;
    let r: Fichero | null = null;
    try {
      if (pestana === "adeudos") {
        const elegidos = (vencimientos ?? []).filter((v) => sel.has(claveVenc(v))).map((v) => ({ tipo: v.tipo, documentoId: v.documentoId, numero: v.numero }));
        const cuerpo = { vencimientos: elegidos, fechaCobro: fechaOp || null, esquema: esquemaRemesa || null, cuentaBancariaId: bancoAbono || null };
        if (formato === "sepa") {
          const d = await api.post<{ ficheroXml: string; nombreArchivo: string; numeroAdeudos: number; total: number; omitidas: string[] }>("/tesoreria/remesa", cuerpo);
          r = { fichero: d.ficheroXml, nombreArchivo: d.nombreArchivo, numero: d.numeroAdeudos, total: d.total, omitidos: d.omitidas };
        } else {
          const d = await api.post<{ fichero: string; nombreArchivo: string; numeroRegistros: number; total: number; omitidos: string[] }>("/tesoreria/cuaderno19", cuerpo);
          r = { fichero: d.fichero, nombreArchivo: d.nombreArchivo, numero: d.numeroRegistros, total: d.total, omitidos: d.omitidos };
        }
      } else {
        const cuerpo = { gastoIds: [...sel], fechaPago: fechaOp || null, cuentaBancariaId: bancoCargo || null };
        if (formato === "transferencia") {
          const d = await api.post<{ fichero: string; nombreArchivo: string; numeroPagos: number; total: number; omitidos: string[]; ibanCargo?: string | null }>("/tesoreria/transferencias", cuerpo);
          r = { fichero: d.fichero, nombreArchivo: d.nombreArchivo, numero: d.numeroPagos, total: d.total, omitidos: d.omitidos, ibanCargo: d.ibanCargo };
        } else {
          const d = await api.post<{ fichero: string; nombreArchivo: string; numeroRegistros: number; total: number; omitidos: string[]; ibanCargo?: string | null }>("/tesoreria/confirming", cuerpo);
          r = { fichero: d.fichero, nombreArchivo: d.nombreArchivo, numero: d.numeroRegistros, total: d.total, omitidos: d.omitidos, ibanCargo: d.ibanCargo };
        }
      }
    } catch (e) {
      setError((e as Error).message);
      return;
    }
    if (!r) return;
    setResultado(r);
    setSel(new Set());
    if (r.numero > 0) {
      descargar(r.nombreArchivo, r.fichero);
      toast(`Fichero generado: ${r.numero} operaciones.`, "ok");
    }
    if (pestana === "adeudos") { cargarVencimientos(); cargarRemesas(); } else cargarPagos();
  }

  // --- Remesas generadas ---------------------------------------------------------------------
  async function abrirRemesa(id: string) {
    setDevolviendo(null); setMotivo(""); setFechaAbono("");
    const r = await api.get<Remesa>(`/tesoreria/remesas/${id}`).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (r) setDetalle(r);
  }
  // Desde una factura se llega a la remesa en la que va su recibo.
  const pedida = useConsulta().get("remesa");
  useEffect(() => {
    if (pedida) void abrirRemesa(pedida);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pedida]);
  function tras(r: Remesa | null, aviso: string) {
    if (!r) return;
    setDetalle(r); setDevolviendo(null); setMotivo("");
    toast(aviso, "ok");
    cargarRemesas(); cargarVencimientos();
  }
  async function descargarRemesa(r: Remesa) {
    const f = await api.get<{ nombreArchivo: string; contenido: string }>(`/tesoreria/remesas/${r.id}/fichero`).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (f) descargar(f.nombreArchivo, f.contenido);
  }
  async function cobrarRemesa(r: Remesa) {
    if (!window.confirm(`¿Marcar la remesa nº ${r.numero} como cobrada? Se registrará el cobro de cada adeudo incluido.`)) return;
    const res = await api.post<Remesa>(`/tesoreria/remesas/${r.id}/cobrar`, { fecha: fechaAbono || null }).catch((e: Error) => { toast(e.message, "err"); return null; });
    tras(res, `Remesa nº ${r.numero} cobrada.`);
  }
  async function anularRemesa(r: Remesa) {
    if (!window.confirm(`¿Anular la remesa nº ${r.numero}? Sus vencimientos volverán a poder remesarse.`)) return;
    const res = await api.post<Remesa>(`/tesoreria/remesas/${r.id}/anular`, {}).catch((e: Error) => { toast(e.message, "err"); return null; });
    tras(res, `Remesa nº ${r.numero} anulada.`);
  }
  async function devolverLinea(r: Remesa, l: LineaRemesa) {
    const res = await api.post<Remesa>(`/tesoreria/remesas/${r.id}/lineas/${l.id}/devolver`, { motivo: motivo.trim() || null }).catch((e: Error) => { toast(e.message, "err"); return null; });
    tras(res, `Adeudo de ${l.descripcion} devuelto.`);
  }

  const colsRemesas: Columna<Remesa>[] = [
    { clave: "num", titulo: "Nº", render: (r) => <strong>{r.numero}</strong> },
    { clave: "fecha", titulo: "Generada", render: (r) => fecha(r.creadoEn) },
    { clave: "cargo", titulo: "Primer cargo", render: (r) => (r.fechaCargo ? fecha(r.fechaCargo) : "—") },
    { clave: "formato", titulo: "Formato", filtro: "opciones", render: (r) => (r.formato === "SepaXml" ? `SEPA ${r.esquema}` : "Cuaderno 19") },
    { clave: "adeudos", titulo: "Adeudos", suma: (t) => cantidad(t), numerica: true, render: (r) => (r.devueltos > 0 ? `${r.numeroAdeudos} (${r.devueltos} dev.)` : String(r.numeroAdeudos)) },
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (r) => eur(r.total) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (r) => estadoRemesa(r.estado) },
  ];

  const formatos = pestana === "adeudos"
    ? [{ v: "sepa", t: "SEPA pain.008 (Norma 19.14)" }, { v: "cuaderno19", t: "Cuaderno 19 clásico (CSB)" }]
    : [{ v: "transferencia", t: "Transferencias SEPA pain.001 (Cuaderno 34)" }, { v: "confirming", t: "Confirming (Cuaderno 68)" }];

  const pestanas: { id: Pestana; texto: string }[] = [
    { id: "adeudos", texto: "Adeudos a clientes" },
    { id: "remesas", texto: "Remesas generadas" },
    { id: "pagos", texto: "Pagos a proveedores" },
  ];

  const celda = { padding: "8px 12px" } as const;
  const cabecera = { padding: "10px 12px" } as const;

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Remesas</h1>
      <div style={{ display: "flex", gap: 4, borderBottom: "1px solid var(--line)", marginBottom: 16 }}>
        {pestanas.map((p) => (
          <button key={p.id} onClick={() => setPestana(p.id)}
            className={pestana === p.id ? "btn small" : "btn small ghost"}
            style={{ borderRadius: "var(--radius) var(--radius) 0 0", borderBottom: pestana === p.id ? "2px solid var(--brand1)" : "2px solid transparent" }}>
            {p.texto}
          </button>
        ))}
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      {pestana !== "remesas" && (
        <div style={{ display: "flex", gap: 12, flexWrap: "wrap", alignItems: "flex-end", marginBottom: 12 }}>
          <div>
            <label htmlFor="re_formato">Formato</label>
            <select id="re_formato" value={formato} onChange={(e) => { setFormato(e.target.value); setSel(new Set()); }}>
              {formatos.map((f) => (<option key={f.v} value={f.v}>{f.t}</option>))}
            </select>
          </div>
          <div>
            <label htmlFor="re_fecha">{pestana === "adeudos" ? "Cargo no antes de" : "Fecha de pago"}</label>
            <input id="re_fecha" type="date" value={fechaOp} onChange={(e) => setFechaOp(e.target.value)} />
          </div>
          {pestana === "adeudos" && (
            <div>
              <label htmlFor="re_banco">Banco de abono</label>
              <select id="re_banco" value={bancoAbono ?? ""} onChange={(e) => { setBancoAbono(e.target.value); setSel(new Set()); }}>
                <option value="">El IBAN de los datos de cobro</option>
                {bancos.map((b) => (<option key={b.id} value={b.id}>{b.alias} · {b.iban}</option>))}
              </select>
            </div>
          )}
          {pestana === "pagos" && (
            <div>
              <label htmlFor="re_cargo">Banco de cargo</label>
              <select id="re_cargo" value={bancoCargo ?? ""} onChange={(e) => { setBancoCargo(e.target.value); setSel(new Set()); }}>
                <option value="">El IBAN de los datos de cobro</option>
                {bancos.map((b) => (<option key={b.id} value={b.id}>{b.alias} · {b.iban}</option>))}
              </select>
            </div>
          )}
          {pestana === "adeudos" && formato === "sepa" && (
            <div>
              <label htmlFor="re_esquema">Esquema</label>
              <select id="re_esquema" value={esquema} onChange={(e) => { setEsquema(e.target.value); setSel(new Set()); }}>
                <option value="">Automático (según los mandatos)</option>
                <option value="CORE">CORE · básico</option>
                <option value="B2B">B2B · entre empresas</option>
              </select>
            </div>
          )}
          <div>
            <label htmlFor="re_hasta">Vencen hasta</label>
            <input id="re_hasta" type="date" value={hasta} onChange={(e) => { setHasta(e.target.value); setSel(new Set()); }} />
          </div>
          <div style={{ marginLeft: "auto", display: "flex", alignItems: "center", gap: 10 }}>
            <span className="pill">{sel.size} seleccionados · {eur(totalSel)}</span>
            <button className="btn" onClick={generar} disabled={sel.size === 0}>Generar fichero</button>
          </div>
        </div>
      )}

      {pestana === "adeudos" && (
        <>
          {vencimientos === null && !error && <p className="muted">Cargando…</p>}
          {vencimientos && vencimientos.length === 0 && <p className="muted">No hay vencimientos pendientes de cobro.</p>}
          {vencimientos && vencimientos.length > 0 && (
            <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto", maxHeight: 520 }}>
              <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
                <thead>
                  <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                    <th style={{ ...cabecera, width: 36 }}>
                      <input type="checkbox" aria-label="Seleccionar todos" checked={sel.size > 0 && sel.size === elegibles.length} onChange={todos} disabled={elegibles.length === 0} />
                    </th>
                    <th style={cabecera}>Documento</th>
                    <th style={cabecera}>Cliente</th>
                    <th style={cabecera}>Vence</th>
                    <th style={{ ...cabecera, textAlign: "right" }}>Pendiente</th>
                    <th style={cabecera}>{formato === "sepa" ? "Mandato" : "Cuenta de cargo"}</th>
                    <th style={cabecera}>Situación</th>
                  </tr>
                </thead>
                <tbody>
                  {vencimientos.map((v) => {
                    const k = claveVenc(v);
                    const libre = libreEn(v);
                    return (
                      <tr key={k} style={{ borderTop: "1px solid var(--line)", cursor: libre ? "pointer" : "default", opacity: libre ? 1 : 0.75 }} onClick={() => libre && alternar(k)}>
                        <td style={celda}>
                          <input type="checkbox" checked={sel.has(k)} disabled={!libre} onChange={() => alternar(k)} onClick={(e) => e.stopPropagation()}
                            aria-label={`Seleccionar ${v.referencia} plazo ${v.numero}`} />
                        </td>
                        <td style={celda}><strong>{v.referencia}</strong>{v.totalPlazos > 1 && <span className="muted"> · plazo {v.numero}/{v.totalPlazos}</span>}</td>
                        <td style={celda}>
                          {v.clienteNombre}
                          {v.bancoPropio && <span className="pill" title="Banco propio fijado en sus condiciones de esta empresa"> {v.bancoPropio}</span>}
                        </td>
                        <td style={celda}>{fecha(v.fechaVencimiento)}</td>
                        <td style={{ ...celda, textAlign: "right", fontWeight: 600 }}>{eur(v.pendiente)}</td>
                        <td style={celda}>
                          {formato === "sepa" && v.mandatoReferencia && (
                            <><span className="mono">{v.mandatoReferencia}</span> · {v.esquema} {v.secuencia && <span className="pill">{v.secuencia}</span>}</>
                          )}
                          {formato !== "sepa" && v.iban && <span className="mono">{v.iban}</span>}
                          {!(formato === "sepa" ? v.mandatoReferencia : v.iban) && "—"}
                        </td>
                        <td style={celda}>
                          {v.remesaNumero != null && <span className="pill wait">En remesa nº {v.remesaNumero}</span>}
                          {v.remesaNumero == null && !v.domiciliable && <span className="pill err" title={v.motivo ?? undefined}>{situacionCobro(v.motivo)}</span>}
                          {seleccionable(v) && !delEsquema(v, esquemaRemesa) && <span className="pill warn">Va en remesa {v.esquema}</span>}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}

      {pestana === "remesas" && (
        <>
          {remesas === null && !error && <p className="muted">Cargando…</p>}
          {remesas && (
            <div className="tarjeta-lista">
              <DataTable nombres={["remesa", "remesas"]} columnas={colsRemesas} filas={remesas} claveFila={(r) => r.id} onFila={(r) => abrirRemesa(r.id)} vacio="Aún no se ha generado ninguna remesa de adeudos." />
            </div>
          )}
          {detalle && (
            <div style={{ marginTop: 16, background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: 16 }}>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "flex-start", gap: 12, flexWrap: "wrap", marginBottom: 12 }}>
                <div>
                  <h2 style={{ margin: 0, fontSize: 17 }}>Remesa nº {detalle.numero} {estadoRemesa(detalle.estado)}</h2>
                  <div className="muted" style={{ fontSize: 13, marginTop: 4 }}>
                    {detalle.nombreArchivo} · {detalle.numeroAdeudos} adeudos · {eur(detalle.total)}
                    {detalle.ibanAbono && <> · abono en <span className="mono">{detalle.ibanAbono}</span></>}
                    {detalle.fechaCobro && <> · cobrada el {fecha(detalle.fechaCobro)}</>}
                    {detalle.motivoAnulacion && <> · {detalle.motivoAnulacion}</>}
                  </div>
                </div>
                <div style={{ display: "flex", gap: 8, alignItems: "flex-end", flexWrap: "wrap" }}>
                  {detalle.estado === "Generada" && (
                    <>
                      <div>
                        <label htmlFor="re_abono">Fecha de abono</label>
                        <input id="re_abono" type="date" value={fechaAbono} onChange={(e) => setFechaAbono(e.target.value)} />
                      </div>
                      <button className="btn small ghost" onClick={() => anularRemesa(detalle)}>Anular</button>
                    </>
                  )}
                  <button className="btn small secondary" onClick={() => descargarRemesa(detalle)}>Descargar fichero</button>
                  {detalle.estado === "Generada" && <button className="btn small" onClick={() => cobrarRemesa(detalle)}>Marcar cobrada</button>}
                  <button className="btn small ghost" onClick={() => setDetalle(null)} aria-label="Cerrar detalle">✕</button>
                </div>
              </div>
              <div style={{ overflowX: "auto" }}>
                <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
                  <thead>
                    <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                      <th style={cabecera}>Documento</th><th style={cabecera}>Cliente</th><th style={cabecera}>Mandato</th><th style={cabecera}>Vence</th><th style={cabecera}>Cargo</th>
                      <th style={{ ...cabecera, textAlign: "right" }}>Importe</th><th style={cabecera}>Estado</th><th style={cabecera} />
                    </tr>
                  </thead>
                  <tbody>
                    {(detalle.lineas ?? []).map((l) => (
                      <tr key={l.id} style={{ borderTop: "1px solid var(--line)" }}>
                        <td style={celda}>{l.descripcion}</td>
                        <td style={celda}>{l.clienteNombre}</td>
                        <td style={celda}>
                          {l.mandatoReferencia ? <span className="mono" title={l.iban ?? undefined}>{l.mandatoReferencia}</span> : (l.iban ? <span className="mono">{l.iban}</span> : "—")}
                          {l.secuencia && <span className="pill">{l.secuencia}</span>}
                        </td>
                        <td style={celda}>{fecha(l.fechaVencimiento)}</td>
                        <td style={celda}>{fecha(l.fechaCargo)}</td>
                        <td style={{ ...celda, textAlign: "right", fontWeight: 600 }}>{eur(l.importe)}</td>
                        <td style={celda}>{estadoLinea(l.estado)}{l.motivoDevolucion && <span className="muted"> · {l.motivoDevolucion}</span>}</td>
                        <td style={{ ...celda, textAlign: "right", whiteSpace: "nowrap" }}>
                          {l.estado === "Incluida" && detalle.estado !== "Anulada" && devolviendo !== l.id && (
                            <button className="btn small ghost" onClick={() => { setDevolviendo(l.id); setMotivo(""); }}>Devolver</button>
                          )}
                          {devolviendo === l.id && (
                            <span style={{ display: "inline-flex", gap: 6, alignItems: "center" }}>
                              <label htmlFor={`re_mot_${l.id}`} style={{ margin: 0, fontSize: 12.5 }}>Motivo</label>
                              <input id={`re_mot_${l.id}`} value={motivo} onChange={(e) => setMotivo(e.target.value)} style={{ width: 150 }} />
                              <button className="btn small" onClick={() => devolverLinea(detalle, l)}>Confirmar</button>
                              <button className="btn small ghost" onClick={() => setDevolviendo(null)}>Cancelar</button>
                            </span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </>
      )}

      {pestana === "pagos" && (
        <>
          {gastos === null && !error && <p className="muted">Cargando…</p>}
          {gastos && gastos.length === 0 && <p className="muted">No hay gastos pendientes de pago.</p>}
          {gastos && gastos.length > 0 && (
            <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto", maxHeight: 520 }}>
              <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
                <thead>
                  <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                    <th style={{ ...cabecera, width: 36 }}>
                      <input type="checkbox" aria-label="Seleccionar todos" checked={sel.size > 0 && sel.size === gastosLibres.length} onChange={todos} disabled={gastosLibres.length === 0} />
                    </th>
                    <th style={cabecera}>Concepto</th>
                    <th style={cabecera}>Proveedor</th>
                    <th style={cabecera}>Vence</th>
                    <th style={{ ...cabecera, textAlign: "right" }}>Pendiente</th>
                    <th style={cabecera}>Cuenta del proveedor</th>
                    <th style={cabecera}>Situación</th>
                  </tr>
                </thead>
                <tbody>
                  {gastos.map((g) => {
                    const libre = pagableEn(g);
                    return (
                      <tr key={g.gastoId} style={{ borderTop: "1px solid var(--line)", cursor: libre ? "pointer" : "default", opacity: libre ? 1 : 0.75 }} onClick={() => libre && alternar(g.gastoId)}>
                        <td style={celda}>
                          <input type="checkbox" checked={sel.has(g.gastoId)} disabled={!libre} onChange={() => alternar(g.gastoId)} onClick={(e) => e.stopPropagation()} aria-label={`Seleccionar ${g.concepto}`} />
                        </td>
                        <td style={celda}>
                          <strong>{g.concepto}</strong>
                          {g.numeroFacturaProveedor && <span className="muted"> · Fra. {g.numeroFacturaProveedor}</span>}
                        </td>
                        <td style={celda}>
                          {g.proveedorNombre || "—"}
                          {g.bancoPago && <span className="pill" title="Banco propio fijado en sus condiciones de esta empresa"> {g.bancoPago}</span>}
                        </td>
                        <td style={celda}>
                          <span style={g.vencido ? { color: "var(--neg)", fontWeight: 600 } : undefined}>{fecha(g.vence)}</span>
                          {g.totalPlazos > 1 && <span className="muted" style={{ fontSize: 12 }}> · {g.plazosPendientes} de {g.totalPlazos} plazos</span>}
                        </td>
                        <td style={{ ...celda, textAlign: "right", fontWeight: 600 }}>{eur(g.pendiente)}</td>
                        <td style={{ ...celda, whiteSpace: "nowrap" }}>{g.iban ? <span className="mono" title={g.titular ?? undefined}>{g.iban}</span> : "—"}</td>
                        <td style={{ ...celda, whiteSpace: "nowrap" }}>
                          {!g.pagable && (
                            <span className={g.bloqueado ? "pill err" : "pill warn"} title={g.motivo ?? undefined}>
                              {g.bloqueado ? "Pagos bloqueados" : g.medio && SIN_FICHERO.includes(g.medio) ? `Se paga por ${etiquetaMedio(g.medio).toLowerCase()}` : "Otro banco de cargo"}
                            </span>
                          )}
                          {g.pagable && !g.transferible && (
                            <span className={formato === "transferencia" ? "pill err" : "pill"} title={g.motivoTransferencia ?? undefined}>
                              {g.medio === "Confirming" ? "Por confirming" : "Sin cuenta SEPA"}
                            </span>
                          )}
                          {g.pagable && g.confirmable === false && (
                            <span className={formato === "confirming" ? "pill err" : "pill"} title={g.motivoConfirming ?? undefined}>Por transferencia</span>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}

      {resultado && pestana !== "remesas" && (
        <div style={{ marginTop: 16, background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: 14 }}>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 8, flexWrap: "wrap" }}>
            <div>
              <strong>{resultado.nombreArchivo}</strong>
              <div className="muted" style={{ fontSize: 13 }}>
                {resultado.numero} operaciones · {eur(resultado.total)}
                {resultado.ibanCargo && <> · cargo en <span className="mono">{resultado.ibanCargo}</span></>}
              </div>
            </div>
            <button className="btn small secondary" onClick={() => descargar(resultado.nombreArchivo, resultado.fichero)}>Descargar de nuevo</button>
          </div>
          {resultado.omitidos.length > 0 && (
            <div style={{ marginTop: 10 }}>
              <div style={{ fontSize: 12.5, fontWeight: 600, marginBottom: 4 }}>Fuera de la remesa ({resultado.omitidos.length}):</div>
              <ul style={{ margin: 0, paddingLeft: 18, fontSize: 13 }}>
                {resultado.omitidos.map((o, i) => (<li key={i}>{o}</li>))}
              </ul>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
