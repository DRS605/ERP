import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha, cantidad } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import type { Actividad, Cliente, FacturaResumen } from "../lib/tipos";

interface LineaForm {
  productoId: string;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  descuento: number;
  codigoIva: string;
}
const lineaVacia: LineaForm = { productoId: "", descripcion: "", cantidad: 1, precioUnitario: 0, descuento: 0, codigoIva: "IVA21" };

interface LineaDetalle {
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  porcentajeDescuento: number;
  porcentajeIva: number;
  base: number;
}
interface FacturaDetalle extends FacturaResumen {
  fechaOperacion: string;
  clienteCalle: string;
  clienteCodigoPostal: string;
  clientePoblacion: string;
  clienteProvincia: string;
  clientePais: string;
  porcentajeIrpf: number;
  recargoTotal: number;
  lineas: LineaDetalle[];
  mencionFiscal?: string | null;
  motivoRectificacion?: string | null;
  motivoAnulacion?: string | null;
  rectificaNumero?: string | null;
  rectificaFecha?: string | null;
}

/** Domicilio del destinatario en líneas (calle; CP población (provincia); país si no es España). */
function domicilioDestinatario(f: Pick<FacturaDetalle, "clienteCalle" | "clienteCodigoPostal" | "clientePoblacion" | "clienteProvincia" | "clientePais">): string[] {
  const lineas: string[] = [];
  if (f.clienteCalle?.trim()) lineas.push(f.clienteCalle.trim());
  let localidad = [f.clienteCodigoPostal, f.clientePoblacion].filter((x) => x && x.trim()).map((x) => x.trim()).join(" ");
  const provincia = f.clienteProvincia?.trim();
  if (provincia && provincia.toLowerCase() !== (f.clientePoblacion ?? "").trim().toLowerCase()) {
    localidad = localidad ? `${localidad} (${provincia})` : provincia;
  }
  if (localidad) lineas.push(localidad);
  const pais = f.clientePais?.trim();
  if (pais && !["ES", "ESP", "ESPAÑA", "ESPANA"].includes(pais.toUpperCase())) lineas.push(pais.toUpperCase());
  return lineas;
}
interface Producto {
  id: string;
  nombre: string;
  referencia: string | null;
  precioUnitario: number;
  codigoIva: string;
  tipo?: string;
}
interface Impuesto {
  codigo: string;
  nombre: string;
  porcentaje: number;
  recargoEquivalencia?: number;
}
interface Comercial { id: string; nombre: string; }
interface FormaPago { id: string; nombre: string; }

function estadoPill(estado: string) {
  const tipo = estado === "Emitida" ? "ok" : estado === "Anulada" ? "err" : "warn";
  return <span className={`pill ${tipo}`}>{estado}</span>;
}

const IVA_FALLBACK: Impuesto[] = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4 },
  { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4, recargoEquivalencia: 0.5 },
  { codigo: "IVA0", nombre: "Exento", porcentaje: 0, recargoEquivalencia: 0 },
];

export function Facturas() {
  const toast = useToast();
  const [facturas, setFacturas] = useState<FacturaResumen[] | null>(null);
  const [error, setError] = useState("");
  const [detalle, setDetalle] = useState<FacturaDetalle | null>(null);

  const [creando, setCreando] = useState(false);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [actividades, setActividades] = useState<Actividad[]>([]);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [impuestos, setImpuestos] = useState<Impuesto[]>(IVA_FALLBACK);
  const [comerciales, setComerciales] = useState<Comercial[]>([]);
  const [formasPago, setFormasPago] = useState<FormaPago[]>([]);
  const [clienteId, setClienteId] = useState("");
  const [actividadId, setActividadId] = useState("");
  const [comercialId, setComercialId] = useState("");
  const [formaPagoId, setFormaPagoId] = useState("");
  const [recargo, setRecargo] = useState(false);
  const [lineas, setLineas] = useState<LineaForm[]>([{ ...lineaVacia }]);

  const cargar = useCallback(() => {
    api.get<FacturaResumen[]>("/facturas").then(setFacturas).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const ivaPorCodigo = useMemo(() => {
    const m = new Map<string, Impuesto>();
    for (const i of impuestos) m.set(i.codigo, i);
    return m;
  }, [impuestos]);

  // El recargo de equivalencia lo fija la ficha del cliente; sin él, se puede marcar a mano.
  const recargoDeFicha = !!clientes.find((c) => c.id === clienteId)?.recargoEquivalencia;
  const conRecargo = recargo || recargoDeFicha;

  // Totales en vivo de las líneas que se están tecleando. El recargo solo grava entregas de bienes
  // con IVA: ni servicios ni líneas exentas.
  const totales = useMemo(() => {
    let base = 0;
    let iva = 0;
    let rec = 0;
    for (const l of lineas) {
      if (!l.descripcion.trim() && !l.productoId) continue;
      const b = (Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100);
      const imp = ivaPorCodigo.get(l.codigoIva);
      const pIva = imp?.porcentaje ?? 0;
      base += b;
      iva += b * (pIva / 100);
      const servicio = productos.find((p) => p.id === l.productoId)?.tipo === "Servicio";
      if (conRecargo && pIva > 0 && !servicio) rec += b * ((imp?.recargoEquivalencia ?? 0) / 100);
    }
    rec = Math.round(rec * 100) / 100;
    return { base, iva, rec, total: base + iva + rec };
  }, [lineas, ivaPorCodigo, conRecargo, productos]);

  function abrirNueva() {
    setClienteId("");
    setActividadId("");
    setComercialId("");
    setFormaPagoId("");
    setRecargo(false);
    setLineas([{ ...lineaVacia }]);
    api.get<Cliente[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<Actividad[]>("/actividades/visibles?area=Ventas").then(setActividades).catch(() => setActividades([]));
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
    api.get<Impuesto[]>("/impuestos").then((i) => setImpuestos(i.length ? i : IVA_FALLBACK)).catch(() => setImpuestos(IVA_FALLBACK));
    api.get<Comercial[]>("/comerciales").then(setComerciales).catch(() => setComerciales([]));
    api.get<FormaPago[]>("/formas-pago").then(setFormasPago).catch(() => setFormasPago([]));
    setCreando(true);
  }

  function setLinea(i: number, cambios: Partial<LineaForm>) {
    setLineas((ls) => ls.map((x, j) => (j === i ? { ...x, ...cambios } : x)));
  }
  // Enganche con Artículos: al elegir uno, rellena descripción, precio e IVA.
  function elegirProducto(i: number, id: string) {
    const p = productos.find((x) => x.id === id);
    if (!p) {
      setLinea(i, { productoId: "" });
      return;
    }
    setLinea(i, { productoId: id, descripcion: p.nombre, precioUnitario: p.precioUnitario, codigoIva: p.codigoIva || "IVA21" });
  }

  async function emitir() {
    if (!clienteId) {
      toast("Selecciona un cliente.", "err");
      return;
    }
    const utiles = lineas.filter((l) => l.descripcion.trim() !== "" || l.productoId);
    if (utiles.length === 0) {
      toast("Añade al menos una línea.", "err");
      return;
    }
    try {
      await api.post("/facturas", {
        clienteId,
        actividadNegocioId: actividadId || null,
        comercialId: comercialId || null,
        formaPagoId: formaPagoId || null,
        recargoEquivalencia: conRecargo,
        lineas: utiles.map((l) => ({
          productoId: l.productoId || null,
          descripcion: l.descripcion,
          cantidad: Number(l.cantidad) || 0,
          precioUnitario: Number(l.precioUnitario) || 0,
          porcentajeDescuento: Number(l.descuento) || 0,
          codigoIva: l.codigoIva,
        })),
      });
      setCreando(false);
      toast("Factura emitida.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo emitir la factura.", "err");
    }
  }

  const hayDescuentos = !!detalle?.lineas.some((l) => l.porcentajeDescuento);

  async function abrir(f: FacturaResumen) {
    try {
      setDetalle(await api.get<FacturaDetalle>(`/facturas/${f.id}`));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo abrir la factura.");
    }
  }

  const columnas: Columna<FacturaResumen>[] = [
    { clave: "num", titulo: "Número", render: (f) => <strong className="mono">{f.numeroCompleto}</strong> },
    { clave: "cliente", titulo: "Cliente", render: (f) => f.clienteNombre },
    { clave: "fecha", titulo: "Emisión", render: (f) => fecha(f.fechaEmision) },
    { clave: "estado", titulo: "Estado", render: (f) => estadoPill(f.estado) },
    { clave: "total", titulo: "Total", numerica: true, render: (f) => <strong>{eur(f.total)}</strong> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Facturas</h1>
        <button className="btn small" onClick={abrirNueva}>+ Nueva factura</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {facturas === null && !error && <p className="muted">Cargando…</p>}

      {facturas && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={facturas} claveFila={(f) => f.id} onFila={abrir} vacio="Aún no hay facturas." />
        </div>
      )}

      {detalle && (
        <Modal titulo={`${detalle.tipo === "Rectificativa" ? "Factura rectificativa" : "Factura"} ${detalle.numeroCompleto}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: 8 }}>
            <div>
              <div className="muted" style={{ fontSize: 12 }}>Cliente</div>
              <strong>{detalle.clienteNombre}</strong>
              {detalle.clienteNif && <div className="mono">{detalle.clienteNif}</div>}
              {domicilioDestinatario(detalle).map((l) => (<div key={l}>{l}</div>))}
            </div>
            <div style={{ textAlign: "right" }}>
              <div className="muted" style={{ fontSize: 12 }}>Emisión</div>
              <strong>{fecha(detalle.fechaEmision)}</strong>
              {detalle.fechaOperacion && detalle.fechaOperacion !== detalle.fechaEmision && (
                <div>Operación: {fecha(detalle.fechaOperacion)}</div>
              )}
              <div style={{ marginTop: 4 }}>{estadoPill(detalle.estado)}</div>
            </div>
          </div>

          {detalle.tipo === "Rectificativa" && (
            <div style={{ marginTop: 12, padding: "8px 10px", border: "1px solid var(--line)", borderRadius: "var(--radius)" }}>
              <strong>
                {detalle.rectificaNumero
                  ? `Rectifica a la factura ${detalle.rectificaNumero}${detalle.rectificaFecha ? ` de ${fecha(detalle.rectificaFecha)}` : ""}`
                  : "Rectifica a una factura anterior"}
              </strong>
              {detalle.motivoRectificacion && <div>Motivo: {detalle.motivoRectificacion}</div>}
            </div>
          )}
          {detalle.estado === "Anulada" && detalle.motivoAnulacion && (
            <div style={{ marginTop: 12, color: "var(--neg)" }}>Motivo de la anulación: {detalle.motivoAnulacion}</div>
          )}

          <table style={{ width: "100%", borderCollapse: "collapse", marginTop: 16, fontSize: 13 }}>
            <thead>
              <tr>
                <th style={{ textAlign: "left", padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Descripción</th>
                <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Cant.</th>
                <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Precio</th>
                {hayDescuentos && <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Dto.</th>}
                <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>IVA</th>
                <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Base</th>
              </tr>
            </thead>
            <tbody>
              {detalle.lineas.map((l, i) => (
                <tr key={i} style={{ borderBottom: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 6px" }}>{l.descripcion}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{cantidad(l.cantidad)}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{eur(l.precioUnitario)}</td>
                  {hayDescuentos && <td className="num" style={{ padding: "8px 6px" }}>{l.porcentajeDescuento ? `${l.porcentajeDescuento}%` : ""}</td>}
                  <td className="num" style={{ padding: "8px 6px" }}>{l.porcentajeIva}%</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{eur(l.base)}</td>
                </tr>
              ))}
            </tbody>
          </table>

          <div style={{ maxWidth: 260, marginLeft: "auto", marginTop: 14 }}>
            <Tot etiqueta="Base imponible" valor={eur(detalle.baseImponible)} />
            <Tot etiqueta="IVA" valor={eur(detalle.cuotaIva)} />
            {detalle.recargoTotal > 0 && <Tot etiqueta="Recargo de equivalencia" valor={eur(detalle.recargoTotal)} />}
            {detalle.retencionIrpf > 0 && <Tot etiqueta={`Retención IRPF (${detalle.porcentajeIrpf}%)`} valor={`−${eur(detalle.retencionIrpf)}`} />}
            <Tot etiqueta="Total" valor={eur(detalle.total)} fuerte />
          </div>

          {detalle.mencionFiscal && (
            <div className="muted" style={{ marginTop: 12, fontStyle: "italic", fontSize: 13 }}>{detalle.mencionFiscal}</div>
          )}

          <div style={{ display: "flex", gap: 8, marginTop: 18, flexWrap: "wrap" }}>
            <a className="btn small ghost" href={`/facturas/${detalle.id}/pdf`} target="_blank" rel="noreferrer">Ver PDF</a>
            {detalle.tipo !== "Simplificada" && (detalle.clienteNif || detalle.clienteNombre) && (
              <a className="btn small ghost" href={`/facturas/${detalle.id}/facturae.xml`} target="_blank" rel="noreferrer">Facturae (XML)</a>
            )}
          </div>
        </Modal>
      )}

      {creando && (
        <Modal titulo="Nueva factura" onGuardar={emitir} onCerrar={() => setCreando(false)} textoGuardar="Emitir factura">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="f_cliente">Cliente</label>
              <select id="f_cliente" value={clienteId} onChange={(e) => setClienteId(e.target.value)}>
                <option value="">— Selecciona un cliente —</option>
                {clientes.map((c) => (<option key={c.id} value={c.id}>{c.nombre}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="f_comercial">Comercial</label>
              <select id="f_comercial" value={comercialId} onChange={(e) => setComercialId(e.target.value)}>
                <option value="">— Sin comercial —</option>
                {comerciales.map((c) => (<option key={c.id} value={c.id}>{c.nombre}</option>))}
              </select>
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="f_forma">Forma de pago</label>
              <select id="f_forma" value={formaPagoId} onChange={(e) => setFormaPagoId(e.target.value)}>
                <option value="">— Por defecto —</option>
                {formasPago.map((f) => (<option key={f.id} value={f.id}>{f.nombre}</option>))}
              </select>
            </div>
            {actividades.length > 0 && (
              <div>
                <label htmlFor="f_actividad">Actividad</label>
                <select id="f_actividad" value={actividadId} onChange={(e) => setActividadId(e.target.value)}>
                  <option value="">Según el cliente</option>
                  {actividades.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
                </select>
              </div>
            )}
          </div>
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 12 }} title={recargoDeFicha ? "El cliente está en recargo de equivalencia según su ficha" : undefined}>
            <input id="f_recargo" type="checkbox" style={{ width: "auto" }} checked={conRecargo} disabled={recargoDeFicha} onChange={(e) => setRecargo(e.target.checked)} />
            Recargo de equivalencia (cliente minorista)
          </label>

          <div style={{ marginTop: 14 }}>
            <div style={{ display: "grid", gridTemplateColumns: "1.4fr 54px 80px 56px 76px 26px", gap: 6, fontSize: 11.5, color: "var(--muted)", padding: "0 2px 4px" }}>
              <span>Artículo / descripción</span><span className="num">Cant.</span><span className="num">Precio</span><span className="num">Dto%</span><span className="num">IVA</span><span />
            </div>
            {lineas.map((l, i) => (
              <div key={i} style={{ display: "grid", gridTemplateColumns: "1.4fr 54px 80px 56px 76px 26px", gap: 6, marginBottom: 6 }}>
                <div>
                  {productos.length > 0 && (
                    <select value={l.productoId} onChange={(e) => elegirProducto(i, e.target.value)} style={{ marginBottom: 4, fontSize: 12.5 }}>
                      <option value="">Artículo libre…</option>
                      {productos.map((p) => (<option key={p.id} value={p.id}>{p.referencia ? `${p.referencia} · ` : ""}{p.nombre}</option>))}
                    </select>
                  )}
                  <input placeholder="Descripción" value={l.descripcion} onChange={(e) => setLinea(i, { descripcion: e.target.value })} />
                </div>
                <input type="number" value={l.cantidad} onChange={(e) => setLinea(i, { cantidad: Number(e.target.value) })} />
                <input type="number" step="0.01" value={l.precioUnitario} onChange={(e) => setLinea(i, { precioUnitario: Number(e.target.value) })} />
                <input type="number" value={l.descuento} onChange={(e) => setLinea(i, { descuento: Number(e.target.value) })} />
                <select value={l.codigoIva} onChange={(e) => setLinea(i, { codigoIva: e.target.value })}>
                  {impuestos.map((im) => (<option key={im.codigo} value={im.codigo}>{im.porcentaje}%</option>))}
                </select>
                <button className="btn small secondary" type="button" aria-label="Quitar línea" onClick={() => setLineas(lineas.length > 1 ? lineas.filter((_, j) => j !== i) : lineas)}>×</button>
              </div>
            ))}
            <button className="btn small ghost" type="button" onClick={() => setLineas([...lineas, { ...lineaVacia }])}>+ Añadir línea</button>
          </div>

          <div style={{ maxWidth: 260, marginLeft: "auto", marginTop: 14 }}>
            <Tot etiqueta="Base imponible" valor={eur(totales.base)} />
            <Tot etiqueta="IVA" valor={eur(totales.iva)} />
            {totales.rec > 0 && <Tot etiqueta="Recargo de equivalencia" valor={eur(totales.rec)} />}
            <Tot etiqueta="Total" valor={eur(totales.total)} fuerte />
          </div>
        </Modal>
      )}
    </div>
  );
}

function Tot({ etiqueta, valor, fuerte }: { etiqueta: string; valor: string; fuerte?: boolean }) {
  return (
    <div style={{ display: "flex", justifyContent: "space-between", padding: "6px 0", borderTop: fuerte ? "1px solid var(--line)" : undefined, fontWeight: fuerte ? 750 : 400 }}>
      <span className={fuerte ? undefined : "muted"}>{etiqueta}</span>
      <span>{valor}</span>
    </div>
  );
}
