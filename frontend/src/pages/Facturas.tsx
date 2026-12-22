import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { eur, fecha, cantidad, eurPrecio } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import type { Actividad, Cliente, FacturaResumen } from "../lib/tipos";
import { codigoIvaEfectivo, conArticuloLeido, conIvaGeneral, lineaNueva, productosDeVenta } from "../components/EditorLineasVenta";
import { LectorCodigos } from "../components/LectorCodigos";
import { SelectorIva } from "../components/SelectorIva";
import { etiquetaCorta, impuestosDeVenta, nombreImpuesto, useImpuestos, type Impuesto } from "../lib/impuestos";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import { useCentrosCoste, type ImporteCentro } from "../lib/centrosCoste";
import { CentrosDocumento, SelectorCentroCoste } from "../components/CentroCoste";

interface LineaForm {
  productoId: string;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  descuento: number;
  codigoIva: string;
}

interface LineaDetalle {
  productoId?: string | null;
  codigoIva: string;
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
  centrosCoste?: ImporteCentro[] | null;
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
  seVende?: boolean;
  sinRecargo?: boolean;
}
interface LineaRect {
  productoId: string | null;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  descuento: number;
  codigoIva: string;
}
interface Rectificacion { factura: FacturaDetalle; motivo: string; lineas: LineaRect[]; }
interface MovimientoSaldo { id: string; sentido: string; importe: number; fecha: string; metodo: string | null; }
interface Saldo { total: number; liquidado: number; pendiente: number; estado: string; movimientos: MovimientoSaldo[]; }
interface Comercial { id: string; nombre: string; }
interface FormaPago { id: string; nombre: string; }

function estadoPill(estado: string) {
  const tipo = estado === "Emitida" ? "ok" : estado === "Anulada" ? "err" : "warn";
  return <span className={`pill ${tipo}`}>{estado}</span>;
}

export function Facturas() {
  const toast = useToast();
  const riesgo = useControlRiesgo();
  const [facturas, setFacturas] = useState<FacturaResumen[] | null>(null);
  const [error, setError] = useState("");
  const [detalle, setDetalle] = useState<FacturaDetalle | null>(null);
  const [saldo, setSaldo] = useState<Saldo | null>(null);
  const [anulando, setAnulando] = useState(false);
  const [motivoAnular, setMotivoAnular] = useState("");
  const [rect, setRect] = useState<Rectificacion | null>(null);

  const [creando, setCreando] = useState(false);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [actividades, setActividades] = useState<Actividad[]>([]);
  const [productos, setProductos] = useState<Producto[]>([]);
  const { impuestos, general } = useImpuestos(creando || rect !== null);
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  const [comerciales, setComerciales] = useState<Comercial[]>([]);
  const [formasPago, setFormasPago] = useState<FormaPago[]>([]);
  const [clienteId, setClienteId] = useState("");
  const [actividadId, setActividadId] = useState("");
  const [comercialId, setComercialId] = useState("");
  const [formaPagoId, setFormaPagoId] = useState("");
  const centros = useCentrosCoste(creando);
  const [centroCosteId, setCentroCosteId] = useState("");
  const [recargo, setRecargo] = useState(false);
  const [lineas, setLineas] = useState<LineaForm[]>([lineaNueva(general)]);
  useEffect(() => setLineas((ls) => conIvaGeneral(ls, general)), [general]);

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

  // El régimen de IVA del cliente (intracomunitario, exportación, exento, ISP) fija el IVA de las
  // líneas que llevarían cuota, igual que hará el servidor al emitir.
  const tiposIva = useTiposIvaEmpresa(creando);
  const ivaRegimen = useMemo(() => ivaDelRegimen(clientes.find((c) => c.id === clienteId)?.regimenIva, tiposIva), [clientes, clienteId, tiposIva]);
  const ivaLinea = useCallback((codigo: string) => codigoIvaEfectivo(codigo, impuestos, ivaRegimen), [impuestos, ivaRegimen]);

  // Totales en vivo de las líneas que se están tecleando. El recargo solo grava entregas de bienes
  // con IVA: ni servicios, ni líneas exentas, ni artículos sin recargo en su ficha.
  const totales = useMemo(() => {
    let base = 0;
    let iva = 0;
    let rec = 0;
    for (const l of lineas) {
      if (!l.descripcion.trim() && !l.productoId) continue;
      const b = (Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100);
      const codigo = ivaLinea(l.codigoIva);
      const imp = ivaRegimen && codigo === ivaRegimen.codigo ? { ...ivaRegimen, recargoEquivalencia: 0 } : ivaPorCodigo.get(codigo);
      const pIva = imp?.porcentaje ?? 0;
      base += b;
      iva += b * (pIva / 100);
      const articulo = productos.find((p) => p.id === l.productoId);
      if (conRecargo && pIva > 0 && articulo?.tipo !== "Servicio" && !articulo?.sinRecargo) rec += b * ((imp?.recargoEquivalencia ?? 0) / 100);
    }
    rec = Math.round(rec * 100) / 100;
    return { base, iva, rec, total: base + iva + rec };
  }, [lineas, ivaPorCodigo, conRecargo, productos, ivaLinea, ivaRegimen]);

  function abrirNueva() {
    setClienteId("");
    setActividadId("");
    setComercialId("");
    setFormaPagoId("");
    setCentroCosteId("");
    setRecargo(false);
    setLineas([lineaNueva(general)]);
    api.get<Cliente[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<Actividad[]>("/actividades/visibles?area=Ventas").then(setActividades).catch(() => setActividades([]));
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
    api.get<Comercial[]>("/comerciales").then(setComerciales).catch(() => setComerciales([]));
    api.get<FormaPago[]>("/formas-pago?uso=cobros").then(setFormasPago).catch(() => setFormasPago([]));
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
    setLinea(i, { productoId: id, descripcion: p.nombre, precioUnitario: p.precioUnitario, codigoIva: p.codigoIva || general });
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
    const cuerpo = {
      clienteId,
      actividadNegocioId: actividadId || null,
      comercialId: comercialId || null,
      formaPagoId: formaPagoId || null,
      centroCosteId: centroCosteId || null,
      recargoEquivalencia: conRecargo,
      lineas: utiles.map((l) => ({
        productoId: l.productoId || null,
        descripcion: l.descripcion,
        cantidad: Number(l.cantidad) || 0,
        precioUnitario: Number(l.precioUnitario) || 0,
        porcentajeDescuento: Number(l.descuento) || 0,
        codigoIva: ivaLinea(l.codigoIva),
      })),
    };
    try {
      // Emitir pasa por el control de riesgo del cliente: puede avisar, bloquear o pasarla a contado.
      await riesgo.ejecutar(
        (cabeceras) => api.post("/facturas", cuerpo, cabeceras),
        () => {
          setCreando(false);
          toast("Factura emitida.", "ok");
          cargar();
        },
      );
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo emitir la factura.", "err");
    }
  }

  const hayDescuentos = !!detalle?.lineas.some((l) => l.porcentajeDescuento);

  async function abrir(f: { id: string }) {
    try {
      const d = await api.get<FacturaDetalle>(`/facturas/${f.id}`);
      setAnulando(false);
      setMotivoAnular("");
      setDetalle(d);
      cargarSaldo(d.id);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo abrir la factura.");
    }
  }

  function cargarSaldo(id: string) {
    setSaldo(null);
    api.get<Saldo>(`/facturas/${id}/saldo`).then(setSaldo).catch(() => setSaldo(null));
  }

  // Deshacer un cobro devuelve la factura a pendiente por ese importe (y permite anularla).
  async function deshacerCobro(m: MovimientoSaldo) {
    if (!detalle) return;
    if (!window.confirm(`¿Deshacer el cobro de ${eur(m.importe)} del ${fecha(m.fecha)}?`)) return;
    try {
      await api.del(`/tesoreria/movimientos/${m.id}`);
      toast("Cobro deshecho.", "ok");
      cargarSaldo(detalle.id);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo deshacer el cobro.", "err");
    }
  }

  async function anular() {
    if (!detalle) return;
    if (!motivoAnular.trim()) {
      toast("Indica el motivo de la anulación.", "err");
      return;
    }
    try {
      await api.post(`/facturas/${detalle.id}/anular`, { motivo: motivoAnular.trim() });
      toast("Factura anulada.", "ok");
      cargar();
      await abrir(detalle);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo anular la factura.", "err");
    }
  }

  // Rectificativa por sustitución: parte de todas las líneas de la original, con su artículo, para que el
  // stock se mueva solo por la diferencia; la original queda rectificada.
  function abrirRectificar() {
    if (!detalle) return;
    setRect({
      factura: detalle,
      motivo: "",
      lineas: detalle.lineas.map((l) => ({
        productoId: l.productoId ?? null,
        descripcion: l.descripcion,
        cantidad: l.cantidad,
        precioUnitario: l.precioUnitario,
        descuento: l.porcentajeDescuento,
        codigoIva: l.codigoIva || general,
      })),
    });
    setDetalle(null);
  }

  function setLineaRect(i: number, cambios: Partial<LineaRect>) {
    setRect((r) => (r ? { ...r, lineas: r.lineas.map((x, j) => (j === i ? { ...x, ...cambios } : x)) } : r));
  }

  async function emitirRectificativa() {
    if (!rect) return;
    if (!rect.motivo.trim()) throw new Error("Indica el motivo de la rectificación.");
    const utiles = rect.lineas.filter((l) => l.descripcion.trim() !== "" && Number(l.cantidad) > 0);
    if (utiles.length === 0) throw new Error("Deja al menos una línea con descripción y cantidad.");
    await api.post(`/facturas/${rect.factura.id}/rectificar`, {
      motivo: rect.motivo.trim(),
      lineas: utiles.map((l) => ({
        productoId: l.productoId,
        descripcion: l.descripcion,
        cantidad: Number(l.cantidad) || 0,
        precioUnitario: Number(l.precioUnitario) || 0,
        porcentajeDescuento: Number(l.descuento) || 0,
        codigoIva: l.codigoIva,
      })),
    });
    setRect(null);
    toast("Rectificativa emitida.", "ok");
    cargar();
  }

  const totalRect = useMemo(() => {
    if (!rect) return 0;
    let t = 0;
    for (const l of rect.lineas) {
      const b = (Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100);
      t += b * (1 + (ivaPorCodigo.get(l.codigoIva)?.porcentaje ?? 0) / 100);
    }
    return Math.round(t * 100) / 100;
  }, [rect, ivaPorCodigo]);

  // Se anula la factura vigente ordinaria o un ticket; la rectificativa se corrige con otra rectificativa.
  const anulable = !!detalle && detalle.estado === "Emitida" && detalle.tipo !== "Rectificativa";
  const cobros = saldo?.movimientos ?? [];

  const columnas: Columna<FacturaResumen>[] = [
    { clave: "num", titulo: "Número", render: (f) => <strong className="mono">{f.numeroCompleto}</strong> },
    { clave: "cliente", titulo: "Cliente", render: (f) => f.clienteNombre },
    { clave: "fecha", titulo: "Emisión", render: (f) => fecha(f.fechaEmision) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (f) => estadoPill(f.estado) },
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (f) => <strong>{eur(f.total)}</strong> },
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
        <div className="tarjeta-lista">
          <DataTable nombres={["factura", "facturas"]} columnas={columnas} filas={facturas} claveFila={(f) => f.id} onFila={abrir} vacio="Aún no hay facturas." />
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
                  <td className="num" style={{ padding: "8px 6px" }}>{eurPrecio(l.precioUnitario)}</td>
                  {hayDescuentos && <td className="num" style={{ padding: "8px 6px" }}>{l.porcentajeDescuento ? `${l.porcentajeDescuento}%` : ""}</td>}
                  <td className="num" style={{ padding: "8px 6px" }}>{etiquetaCorta({ codigo: l.codigoIva, porcentaje: l.porcentajeIva })}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{eur(l.base)}</td>
                </tr>
              ))}
            </tbody>
          </table>

          <div style={{ maxWidth: 260, marginLeft: "auto", marginTop: 14 }}>
            <Tot etiqueta="Base imponible" valor={eur(detalle.baseImponible)} />
            <Tot etiqueta={nombreImpuesto(detalle.lineas.map((l) => l.codigoIva))} valor={eur(detalle.cuotaIva)} />
            {detalle.recargoTotal > 0 && <Tot etiqueta="Recargo de equivalencia" valor={eur(detalle.recargoTotal)} />}
            {detalle.retencionIrpf > 0 && <Tot etiqueta={`Retención IRPF (${detalle.porcentajeIrpf}%)`} valor={`−${eur(detalle.retencionIrpf)}`} />}
            <Tot etiqueta="Total" valor={eur(detalle.total)} fuerte />
          </div>

          <CentrosDocumento partes={detalle.centrosCoste} />

          {detalle.mencionFiscal && (
            <div className="muted" style={{ marginTop: 12, fontStyle: "italic", fontSize: 13 }}>{detalle.mencionFiscal}</div>
          )}

          {saldo && (cobros.length > 0 || detalle.estado === "Emitida") && (
            <div style={{ marginTop: 16 }}>
              <div style={{ display: "flex", justifyContent: "space-between", alignItems: "baseline" }}>
                <h3 style={{ margin: 0, fontSize: 14 }}>Cobros</h3>
                <span>Pendiente: <strong>{eur(saldo.pendiente)}</strong></span>
              </div>
              {cobros.length === 0 ? (
                <p style={{ margin: "6px 0 0" }}>Sin cobros registrados.</p>
              ) : (
                <table aria-label="Cobros de la factura" style={{ width: "100%", borderCollapse: "collapse", marginTop: 6, fontSize: 13 }}>
                  <tbody>
                    {cobros.map((m) => (
                      <tr key={m.id} style={{ borderBottom: "1px solid var(--line)" }}>
                        <td style={{ padding: "6px" }}>{fecha(m.fecha)}</td>
                        <td style={{ padding: "6px" }}>{m.metodo ?? ""}</td>
                        <td className="num" style={{ padding: "6px" }}>{eur(m.importe)}</td>
                        <td className="num" style={{ padding: "6px", width: 1 }}>
                          <button className="btn small secondary" onClick={() => deshacerCobro(m)}>Deshacer</button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </div>
          )}

          {anulando && (
            <div style={{ marginTop: 16, padding: "10px 12px", border: "1px solid var(--line)", borderRadius: "var(--radius)" }}>
              <p style={{ margin: "0 0 8px" }}>
                La factura no se borra: queda <strong>anulada</strong>, se revierte su asiento y vuelve al almacén la mercancía vendida.
                {cobros.length > 0 && " Antes deshaz sus cobros."}
              </p>
              <label htmlFor="an_motivo">Motivo de la anulación</label>
              <input id="an_motivo" value={motivoAnular} onChange={(e) => setMotivoAnular(e.target.value)} />
              <div style={{ display: "flex", justifyContent: "flex-end", gap: 8, marginTop: 10 }}>
                <button className="btn small secondary" onClick={() => setAnulando(false)}>Cancelar</button>
                <button className="btn small danger" onClick={anular}>Anular factura</button>
              </div>
            </div>
          )}

          <div style={{ display: "flex", gap: 8, marginTop: 18, flexWrap: "wrap" }}>
            <a className="btn small ghost" href={`/facturas/${detalle.id}/pdf`} target="_blank" rel="noreferrer">Ver PDF</a>
            {detalle.tipo !== "Simplificada" && (detalle.clienteNif || detalle.clienteNombre) && (
              <a className="btn small ghost" href={`/facturas/${detalle.id}/facturae.xml`} target="_blank" rel="noreferrer">Facturae (XML)</a>
            )}
            {detalle.estado === "Emitida" && detalle.tipo === "Ordinaria" && (
              <button className="btn small secondary" style={{ marginLeft: "auto" }} onClick={abrirRectificar}>Rectificar…</button>
            )}
            {anulable && !anulando && (
              <button className="btn small secondary" style={detalle.tipo === "Ordinaria" ? undefined : { marginLeft: "auto" }} onClick={() => setAnulando(true)}>Anular…</button>
            )}
          </div>
        </Modal>
      )}

      {rect && (
        <Modal titulo={`Rectificar ${rect.factura.numeroCompleto}`} onGuardar={emitirRectificativa} onCerrar={() => setRect(null)} textoGuardar="Emitir rectificativa">
          <p style={{ marginTop: 0 }}>
            La rectificativa sustituye a esta factura: contabiliza solo la diferencia y hereda sus plazos y cobros. La original queda <em>rectificada</em>.
          </p>
          <label htmlFor="rc_motivo">Motivo de la rectificación</label>
          <input id="rc_motivo" value={rect.motivo} onChange={(e) => setRect({ ...rect, motivo: e.target.value })} />
          {rect.lineas.map((l, i) => (
            <div key={i} style={{ marginTop: 12, paddingTop: 10, borderTop: "1px solid var(--line)" }}>
              <label htmlFor={`rc_desc_${i}`}>Descripción</label>
              <input id={`rc_desc_${i}`} value={l.descripcion} onChange={(e) => setLineaRect(i, { descripcion: e.target.value })} />
              <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr 1fr auto", gap: 8, alignItems: "end" }}>
                <div>
                  <label htmlFor={`rc_cant_${i}`}>Cant.</label>
                  <input id={`rc_cant_${i}`} type="number" step="0.001" value={l.cantidad} onChange={(e) => setLineaRect(i, { cantidad: Number(e.target.value) })} />
                </div>
                <div>
                  <label htmlFor={`rc_prec_${i}`}>Precio €</label>
                  <input id={`rc_prec_${i}`} type="number" step="0.0001" value={l.precioUnitario} onChange={(e) => setLineaRect(i, { precioUnitario: Number(e.target.value) })} />
                </div>
                <div>
                  <label htmlFor={`rc_dto_${i}`}>Dto %</label>
                  <input id={`rc_dto_${i}`} type="number" step="0.01" value={l.descuento} onChange={(e) => setLineaRect(i, { descuento: Number(e.target.value) })} />
                </div>
                <div>
                  <label htmlFor={`rc_iva_${i}`}>IVA</label>
                  <SelectorIva corto id={`rc_iva_${i}`} valor={l.codigoIva} opciones={deVenta} onCambio={(codigoIva) => setLineaRect(i, { codigoIva })} />
                </div>
                <button
                  className="btn small secondary"
                  title="Quitar la línea"
                  disabled={rect.lineas.length <= 1}
                  onClick={() => setRect({ ...rect, lineas: rect.lineas.filter((_, j) => j !== i) })}
                >✕</button>
              </div>
            </div>
          ))}
          <div style={{ textAlign: "right", marginTop: 12 }}>Base + {nombreImpuesto(rect.lineas.map((l) => l.codigoIva))} corregidos: <strong>{eur(totalRect)}</strong></div>
        </Modal>
      )}

      {creando && (
        <Modal titulo="Nueva factura" onGuardar={emitir} onCerrar={() => setCreando(false)} textoGuardar="Emitir factura">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="f_cliente">Cliente</label>
              <select id="f_cliente" value={clienteId} onChange={(e) => setClienteId(e.target.value)}>
                <option value="">— Selecciona un cliente —</option>
                {clientes.map((c) => (<option key={c.id} value={c.id} disabled={!!c.esPotencial}>{c.esPotencial ? `${c.nombre} (potencial: solo presupuestos)` : c.nombre}</option>))}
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
            {centros.length > 0 && (
              <div>
                <label htmlFor="f_centro">Centro de coste</label>
                <SelectorCentroCoste id="f_centro" centros={centros} valor={centroCosteId} onCambio={setCentroCosteId} vacio="Según los artículos" />
              </div>
            )}
          </div>
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 12 }} title={recargoDeFicha ? "El cliente está en recargo de equivalencia según su ficha" : undefined}>
            <input id="f_recargo" type="checkbox" style={{ width: "auto" }} checked={conRecargo} disabled={recargoDeFicha} onChange={(e) => setRecargo(e.target.checked)} />
            Recargo de equivalencia (cliente minorista)
          </label>

          <div style={{ marginTop: 14 }}>
            <LectorCodigos uso="Venta" onLeido={(l) => { setLineas((ls) => conArticuloLeido(ls, l)); }} />
            <div style={{ marginTop: 12, display: "grid", gridTemplateColumns: "1.4fr 54px 80px 56px 76px 26px", gap: 6, fontSize: 11.5, color: "var(--muted)", padding: "0 2px 4px" }}>
              <span>Artículo / descripción</span><span className="num">Cant.</span><span className="num">Precio</span><span className="num">Dto%</span><span className="num">IVA</span><span />
            </div>
            {lineas.map((l, i) => (
              <div key={i} style={{ display: "grid", gridTemplateColumns: "1.4fr 54px 80px 56px 76px 26px", gap: 6, marginBottom: 6 }}>
                <div>
                  {productos.length > 0 && (
                    <select value={l.productoId} onChange={(e) => elegirProducto(i, e.target.value)} style={{ marginBottom: 4, fontSize: 12.5 }}>
                      <option value="">Artículo libre…</option>
                      {productosDeVenta(productos, l.productoId).map((p) => (<option key={p.id} value={p.id}>{p.referencia ? `${p.referencia} · ` : ""}{p.nombre}</option>))}
                    </select>
                  )}
                  <input aria-label="Descripción" value={l.descripcion} onChange={(e) => setLinea(i, { descripcion: e.target.value })} />
                </div>
                <input type="number" value={l.cantidad} onChange={(e) => setLinea(i, { cantidad: Number(e.target.value) })} />
                <input type="number" step="0.01" value={l.precioUnitario} onChange={(e) => setLinea(i, { precioUnitario: Number(e.target.value) })} />
                <input type="number" value={l.descuento} onChange={(e) => setLinea(i, { descuento: Number(e.target.value) })} />
                {ivaRegimen && ivaLinea(l.codigoIva) === ivaRegimen.codigo ? (
                  <select value={ivaRegimen.codigo} disabled aria-label={`IVA de la línea ${i + 1}`} title={`${ivaRegimen.nombre} (${ivaRegimen.codigo})`}>
                    <option value={ivaRegimen.codigo}>{etiquetaCorta(ivaRegimen)}</option>
                  </select>
                ) : (
                  <SelectorIva corto valor={l.codigoIva} opciones={deVenta} nombre={`IVA de la línea ${i + 1}`} onCambio={(codigoIva) => setLinea(i, { codigoIva })} />
                )}
                <button className="btn small secondary" type="button" aria-label="Quitar línea" onClick={() => setLineas(lineas.length > 1 ? lineas.filter((_, j) => j !== i) : lineas)}>×</button>
              </div>
            ))}
            <button className="btn small ghost" type="button" onClick={() => setLineas([...lineas, lineaNueva(general)])}>+ Añadir línea</button>
            {ivaRegimen && (
              <p className="aviso" role="note">IVA según el régimen del cliente: {ivaRegimen.nombre} ({ivaRegimen.codigo}, {ivaRegimen.porcentaje} %).</p>
            )}
          </div>

          <div style={{ maxWidth: 260, marginLeft: "auto", marginTop: 14 }}>
            <Tot etiqueta="Base imponible" valor={eur(totales.base)} />
            <Tot etiqueta={nombreImpuesto(lineas.filter((l) => l.descripcion.trim() || l.productoId).map((l) => ivaLinea(l.codigoIva)))} valor={eur(totales.iva)} />
            {totales.rec > 0 && <Tot etiqueta="Recargo de equivalencia" valor={eur(totales.rec)} />}
            <Tot etiqueta="Total" valor={eur(totales.total)} fuerte />
          </div>
        </Modal>
      )}
      {riesgo.dialogo}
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
