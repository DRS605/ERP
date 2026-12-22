import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { fechaIso } from "../lib/tabla";
import { Modal } from "../components/Modal";
import { conElActual, esIgic, etiquetaCorta, nombreImpuesto, useImpuestos, type Impuesto } from "../lib/impuestos";
import { ivaDeCompra, ivasDeCompra, type TipoIvaEmpresa } from "../lib/regimenIva";
import type { RegimenIvaProveedor } from "../lib/tipos";
import { useCentrosCoste, type ImporteCentro } from "../lib/centrosCoste";
import { CentrosDocumento, SelectorCentroCoste } from "../components/CentroCoste";
import { descargarDocumentoCompra, documentoPara, nombreDocumento, referenciaDocumento, textoFirma, type DocumentoExpedido } from "../lib/documentosCompra";

interface Gasto {
  id: string;
  proveedorId: string | null;
  proveedorTexto: string | null;
  concepto: string;
  fecha: string;
  baseImponible: number;
  codigoIva: string;
  porcentajeIva: number;
  cuotaIva: number;
  porcentajeIrpf: number;
  retencionIrpf: number;
  total: number;
  estado: string;
  numeroFacturaProveedor: string | null;
  proveedorNif: string | null;
  claveRetencion: string | null;
  /** Forma de pago con la que se paga; la fecha del último plazo y los plazos (uno si es al contado). */
  formaPagoId?: string | null;
  fechaVencimiento?: string | null;
  vencimientos?: { numero: number; fecha: string; importe: number }[] | null;
  /** Recibo de compensación del REAGP o autofactura que expidió la empresa (su nº es numeroFacturaProveedor). */
  documentoExpedido?: DocumentoExpedido | null;
  lugarOperacion?: string | null;
  /** Fecha en que el titular firmó el recibo (o el proveedor aceptó la autofactura). */
  firmadoEn?: string | null;
  /** A qué centros va; con sus nombres solo al leer el gasto, no en la lista. */
  centrosCoste?: ImporteCentro[] | null;
}
interface Proveedor {
  id: string;
  nombre: string;
  nifFiscal?: string | null;
  nifIva?: string | null;
  porcentajeIrpfDefecto?: number;
  claveRetencion?: string | null;
  regimenIva?: RegimenIvaProveedor;
  codigoIvaDefecto?: string | null;
  formaPagoDefectoId?: string | null;
  autofacturacionDesde?: string | null;
}
interface FormaPago { id: string; nombre: string; activo: boolean; generaVencimiento: boolean; resumenPlazos?: string; }
/** Condiciones del proveedor en la empresa activa (las que deciden cómo vence un gasto suyo sin forma indicada). */
interface CondicionesProveedor { formaPagoId: string | null; diasVencimiento: number; diasPago: number[]; }
interface ClaveRetencion { codigo: string; nombre: string; modelo: number; }

const ESTADOS: Record<string, { texto: string; clase: string }> = {
  Registrado: { texto: "Registrado", clase: "ok" },
  PendienteAprobacion: { texto: "Pendiente de aprobación", clase: "warn" },
  Anulado: { texto: "Anulado", clase: "err" },
};
const nifDe = (p?: Proveedor) => (p?.nifFiscal || p?.nifIva || "").trim();

interface Form {
  concepto: string;
  proveedorId: string;
  proveedorTexto: string;
  proveedorNif: string;
  numeroFacturaProveedor: string;
  baseImponible: string;
  codigoIva: string;
  porcentajeIrpf: string;
  claveRetencion: string;
  fecha: string;
  formaPagoId: string;
  lugarOperacion: string;
  centroCosteId: string;
}
interface FormEdicion {
  concepto: string;
  fecha: string;
  numeroFacturaProveedor: string;
  proveedorNif: string;
  claveRetencion: string;
  formaPagoId: string;
  lugarOperacion: string;
}
/** Qué gastos se ven en la lista: todos, solo los recibos o las autofacturas, o los que esperan la firma. */
type FiltroDocumento = "" | "ReciboCompensacion" | "Autofactura" | "SinFirmar";
const hoy = () => new Date().toISOString().slice(0, 10);
const vacio = (codigoIva: string): Form => ({ concepto: "", proveedorId: "", proveedorTexto: "", proveedorNif: "", numeroFacturaProveedor: "", baseImponible: "", codigoIva, porcentajeIrpf: "0", claveRetencion: "", fecha: hoy(), formaPagoId: "", lugarOperacion: "", centroCosteId: "" });
const pendienteDeFirma = (g: Gasto) => !!g.documentoExpedido && !g.firmadoEn && g.estado !== "Anulado";
const listaDias = (dias: number[]) => (dias.length > 1 ? `${dias.slice(0, -1).join(", ")} y ${dias[dias.length - 1]}` : String(dias[0] ?? ""));

export function Gastos() {
  const toast = useToast();
  const [gastos, setGastos] = useState<Gasto[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const { impuestos, general } = useImpuestos();
  const [tiposIva, setTiposIva] = useState<TipoIvaEmpresa[]>([]);
  const [claves, setClaves] = useState<ClaveRetencion[]>([]);
  const [edicion, setEdicion] = useState<FormEdicion | null>(null);
  const [error, setError] = useState("");
  const [creando, setCreando] = useState(false);
  const [detalle, setDetalle] = useState<Gasto | null>(null);
  const [form, setForm] = useState<Form>(vacio(general));
  const [formas, setFormas] = useState<FormaPago[]>([]);
  const centros = useCentrosCoste(creando);
  const [centrosDetalle, setCentrosDetalle] = useState<ImporteCentro[]>([]);
  const [condiciones, setCondiciones] = useState<CondicionesProveedor | null>(null);
  const [filtroDoc, setFiltroDoc] = useState<FiltroDocumento>("");
  const [fechaFirma, setFechaFirma] = useState(hoy());

  const cargar = useCallback(() => {
    api.get<Gasto[]>("/gastos").then(setGastos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
    // El catálogo de la empresa trae también los tipos de los regímenes especiales (INTRA, ISP, REAGP…).
    api.get<TipoIvaEmpresa[]>("/tipos-iva").then((t) => setTiposIva(Array.isArray(t) ? t : [])).catch(() => setTiposIva([]));
    api.get<ClaveRetencion[]>("/impuestos/claves-retencion").then(setClaves).catch(() => setClaves([]));
    api.get<FormaPago[]>("/formas-pago?uso=pagos").then((f) => setFormas(Array.isArray(f) ? f : [])).catch(() => setFormas([]));
  }, []);

  const porId = useMemo(() => new Map(proveedores.map((p) => [p.id, p])), [proveedores]);
  const opcionesIva = useMemo(() => {
    const catalogo = ivasDeCompra(tiposIva);
    return conElActual(catalogo.length ? catalogo : impuestos, form.codigoIva);
  }, [tiposIva, impuestos, form.codigoIva]);
  const quienEs = (g: Gasto) => g.proveedorTexto || (g.proveedorId ? porId.get(g.proveedorId)?.nombre ?? "Proveedor" : "—");
  const nifFicha = nifDe(porId.get(form.proveedorId));
  // Al agricultor del REAGP se le expide el recibo de compensación y, con acuerdo de autofacturación, la factura: el
  // número lo pone la serie de la empresa al registrar.
  const documentoAlta = documentoPara(porId.get(form.proveedorId), form.fecha);
  const visibles = useMemo(() => {
    if (!gastos || !filtroDoc) return gastos;
    return gastos.filter((g) => (filtroDoc === "SinFirmar" ? pendienteDeFirma(g) : g.documentoExpedido === filtroDoc));
  }, [gastos, filtroDoc]);
  const nombreClave = (codigo: string | null) => (codigo ? claves.find((c) => c.codigo === codigo)?.nombre ?? codigo : "");
  const nombreForma = (id?: string | null) => (id ? formas.find((f) => f.id === id)?.nombre ?? "Forma de pago" : "");
  const formasElegibles = (actual: string) => formas.filter((f) => f.activo || f.id === actual);

  /** Cómo vencerá el gasto si no se elige forma: la de sus condiciones en la empresa, la habitual o sus días. */
  function comoVence(): string {
    const p = porId.get(form.proveedorId);
    if (!p) return "Al contado";
    const forma = condiciones?.formaPagoId ?? p.formaPagoDefectoId;
    const dias = condiciones?.diasPago?.filter((d) => d > 0) ?? [];
    const base = forma ? nombreForma(forma) : condiciones && condiciones.diasVencimiento > 0 ? `A ${condiciones.diasVencimiento} días` : dias.length ? "Aplazado" : "Al contado";
    return dias.length && !(forma && formas.find((f) => f.id === forma)?.generaVencimiento === false) ? `${base}, días de pago ${listaDias(dias)}` : base;
  }

  function abrirDetalle(g: Gasto) {
    setFechaFirma(hoy());
    setDetalle(g);
    setCentrosDetalle([]);
    if (g.centrosCoste?.length) {
      api.get<Gasto>(`/gastos/${g.id}`).then((l) => setCentrosDetalle(l?.centrosCoste ?? [])).catch(() => undefined);
    }
  }
  function abrirNuevo() {
    setForm(vacio(general));
    setCondiciones(null);
    setCreando(true);
  }
  function elegirProveedor(id: string) {
    const p = porId.get(id);
    setCondiciones(null);
    if (id) {
      api.get<CondicionesProveedor>(`/proveedores/${id}/condiciones`).then(setCondiciones).catch(() => setCondiciones(null));
    }
    setForm({
      ...form,
      proveedorId: id,
      proveedorNif: p ? nifDe(p) : form.proveedorNif,
      // De la ficha: el IVA de su régimen o su IVA por defecto (si no tiene, el general) y su retención.
      codigoIva: p ? ivaDeCompra(p, tiposIva) ?? general : form.codigoIva,
      porcentajeIrpf: p ? String(p.porcentajeIrpfDefecto ?? 0) : form.porcentajeIrpf,
      claveRetencion: p ? p.claveRetencion ?? "" : form.claveRetencion,
    });
  }
  async function guardar() {
    const irpf = Number(form.porcentajeIrpf) || 0;
    const g = await api.post<Gasto>("/gastos", {
      concepto: form.concepto.trim(),
      baseImponible: Number(form.baseImponible) || 0,
      proveedorId: form.proveedorId || null,
      proveedorTexto: form.proveedorId ? null : form.proveedorTexto.trim() || null,
      proveedorNif: form.proveedorNif.trim() || null,
      numeroFacturaProveedor: documentoAlta ? null : form.numeroFacturaProveedor.trim() || null,
      lugarOperacion: documentoAlta ? form.lugarOperacion.trim() || null : null,
      codigoIva: form.codigoIva,
      porcentajeIrpf: irpf,
      claveRetencion: irpf > 0 ? form.claveRetencion || null : null,
      fecha: form.fecha || null,
      formaPagoId: form.formaPagoId || null,
      centroCosteId: form.centroCosteId || null,
    });
    setCreando(false);
    toast(g?.documentoExpedido ? `Gasto registrado con ${g.documentoExpedido === "Autofactura" ? "la autofactura" : "el recibo de compensación"} ${g.numeroFacturaProveedor}.` : "Gasto registrado.", "ok");
    cargar();
  }
  function abrirEdicion(g: Gasto) {
    setEdicion({
      concepto: g.concepto,
      fecha: g.fecha,
      numeroFacturaProveedor: g.numeroFacturaProveedor ?? "",
      proveedorNif: g.proveedorNif ?? "",
      claveRetencion: g.claveRetencion ?? "",
      formaPagoId: g.formaPagoId ?? "",
      lugarOperacion: g.lugarOperacion ?? "",
    });
  }
  async function guardarEdicion() {
    if (!detalle || !edicion) return;
    // PUT parcial: solo viajan los campos de esta pantalla; el proveedor y los importes se conservan.
    // El nº y la fecha de un recibo o una autofactura expedidos no viajan: los fija su serie.
    const cuerpo: Record<string, unknown> = detalle.documentoExpedido
      ? { concepto: edicion.concepto.trim(), proveedorNif: edicion.proveedorNif.trim() || null, formaPagoId: edicion.formaPagoId || null, lugarOperacion: edicion.lugarOperacion.trim() || null }
      : {
          concepto: edicion.concepto.trim(),
          fecha: edicion.fecha,
          numeroFacturaProveedor: edicion.numeroFacturaProveedor.trim() || null,
          proveedorNif: edicion.proveedorNif.trim() || null,
          formaPagoId: edicion.formaPagoId || null,
        };
    if (detalle.porcentajeIrpf > 0) cuerpo.claveRetencion = edicion.claveRetencion || null;
    const g = await api.put<Gasto>(`/gastos/${detalle.id}`, cuerpo);
    setDetalle(g);
    setEdicion(null);
    toast("Gasto actualizado.", "ok");
    cargar();
  }
  async function firmar(quitar: boolean) {
    if (!detalle) return;
    try {
      const g = quitar ? await api.del<Gasto>(`/gastos/${detalle.id}/firma`) : await api.post<Gasto>(`/gastos/${detalle.id}/firma`, { fecha: fechaFirma });
      if (g) setDetalle(g);
      toast(quitar ? "Firma quitada." : detalle.documentoExpedido === "Autofactura" ? "Conformidad anotada." : "Firma anotada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo anotar la firma.", "err");
    }
  }
  async function imprimir() {
    if (!detalle) return;
    try {
      await descargarDocumentoCompra(detalle);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo imprimir.", "err");
    }
  }
  async function anular() {
    if (!detalle || !window.confirm("¿Anular este gasto? Se revertirá su contabilización.")) return;
    try {
      await api.post(`/gastos/${detalle.id}/anular`, {});
      setDetalle(null);
      toast("Gasto anulado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo anular.", "err");
    }
  }

  const columnas: Columna<Gasto>[] = [
    { clave: "fecha", titulo: "Fecha", render: (g) => fecha(g.fecha) },
    {
      clave: "vence", titulo: "Vence", valor: (g) => fechaIso((g.vencimientos ?? [])[0]?.fecha ?? g.fechaVencimiento ?? g.fecha), render: (g) => {
        const plazos = g.vencimientos ?? [];
        return (
          <div>
            <div>{fecha(plazos[0]?.fecha ?? g.fechaVencimiento ?? g.fecha)}</div>
            {plazos.length > 1 && <div className="muted" style={{ fontSize: 12 }}>{plazos.length} plazos</div>}
          </div>
        );
      },
    },
    {
      clave: "prov", titulo: "Proveedor", render: (g) => (
        <div>
          <div>{quienEs(g)}</div>
          {g.proveedorNif && <div className="mono muted" style={{ fontSize: 12 }}>{g.proveedorNif}</div>}
        </div>
      ),
    },
    {
      clave: "concepto", titulo: "Concepto", render: (g) => (
        <div>
          <div>{g.concepto}</div>
          {g.numeroFacturaProveedor && (
            <div className="muted" style={{ fontSize: 12 }}>
              {referenciaDocumento(g.documentoExpedido, g.numeroFacturaProveedor)}
              {pendienteDeFirma(g) && <span className="pill warn" style={{ marginLeft: 6 }}>{g.documentoExpedido === "Autofactura" ? "Sin conformidad" : "Sin firmar"}</span>}
            </div>
          )}
        </div>
      ),
    },
    { clave: "base", titulo: "Base", suma: (t) => eur(t), numerica: true, render: (g) => eur(g.baseImponible) },
    { clave: "iva", titulo: "IVA", numerica: true, render: (g) => (esIgic(g.codigoIva) ? etiquetaCorta({ codigo: g.codigoIva, porcentaje: g.porcentajeIva }) : `${g.porcentajeIva}%`) },
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (g) => <strong>{eur(g.total)}</strong> },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (g) => <span className={`pill ${ESTADOS[g.estado]?.clase ?? "ok"}`}>{ESTADOS[g.estado]?.texto ?? g.estado}</span> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Gastos</h1>
        <div style={{ display: "flex", gap: 8, alignItems: "center" }}>
          <select aria-label="Tipo de documento" value={filtroDoc} onChange={(e) => setFiltroDoc(e.target.value as FiltroDocumento)} style={{ width: "auto" }}>
            <option value="">Todos los gastos</option>
            <option value="ReciboCompensacion">Recibos de compensación (REAGP)</option>
            <option value="Autofactura">Autofacturas</option>
            <option value="SinFirmar">Pendientes de firma o conformidad</option>
          </select>
          <button className="btn small" onClick={abrirNuevo}>+ Nuevo gasto</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {gastos === null && !error && <p className="muted">Cargando…</p>}
      {gastos && (
        <div className="tarjeta-lista">
          <DataTable nombres={["gasto", "gastos"]} columnas={columnas} filas={visibles ?? []} claveFila={(g) => g.id} onFila={abrirDetalle}
            vacio={filtroDoc ? "Ningún gasto con ese documento." : "Aún no hay gastos."} />
        </div>
      )}

      {detalle && !edicion && (
        <Modal titulo="Gasto" onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: 8 }}>
            <div>
              <div className="muted" style={{ fontSize: 12 }}>Proveedor</div>
              <strong>{quienEs(detalle)}</strong>
              <div className="mono" style={{ fontSize: 12.5 }}>{detalle.proveedorNif ?? <span style={{ color: "var(--neg)" }}>Sin NIF</span>}</div>
            </div>
            <div style={{ textAlign: "right" }}>
              <div className="muted" style={{ fontSize: 12 }}>{detalle.documentoExpedido ? `${nombreDocumento(detalle.documentoExpedido)} (expedido por la empresa)` : "Factura del proveedor"}</div>
              <strong>{detalle.numeroFacturaProveedor ?? <span style={{ color: "var(--neg)" }}>Sin número</span>}</strong>
              <div style={{ fontSize: 12.5 }}>{fecha(detalle.fecha)}</div>
            </div>
          </div>
          <p style={{ marginTop: 10 }}>{detalle.concepto}</p>
          {detalle.documentoExpedido && (
            <div className="gasto-documento">
              <div>
                <span className={`pill ${detalle.firmadoEn ? "ok" : "warn"}`}>{textoFirma(detalle.documentoExpedido, detalle.firmadoEn)}</span>
                {detalle.firmadoEn && <span style={{ marginLeft: 6, fontSize: 12.5 }}>el {fecha(detalle.firmadoEn)}</span>}
                {detalle.lugarOperacion && <div style={{ fontSize: 12.5, marginTop: 4 }}>Lugar de la entrega: {detalle.lugarOperacion}</div>}
              </div>
              <div className="gasto-documento-acciones">
                <button className="btn small secondary" onClick={imprimir}>Imprimir {detalle.documentoExpedido === "Autofactura" ? "autofactura" : "recibo"}</button>
                {detalle.estado !== "Anulado" && (detalle.firmadoEn ? (
                  <button className="btn small secondary" onClick={() => firmar(true)}>Quitar firma</button>
                ) : (
                  <>
                    <input type="date" aria-label="Fecha de la firma" value={fechaFirma} min={detalle.fecha} onChange={(e) => setFechaFirma(e.target.value)} style={{ width: "auto" }} />
                    <button className="btn small" onClick={() => firmar(false)}>{detalle.documentoExpedido === "Autofactura" ? "Anotar conformidad" : "Anotar firma"}</button>
                  </>
                ))}
              </div>
            </div>
          )}
          {detalle.claveRetencion && <p style={{ fontSize: 12.5 }}>Clave de retención: <strong>{detalle.claveRetencion}</strong> · {nombreClave(detalle.claveRetencion)}</p>}
          <div className="gasto-pie">
            <div className="gasto-plazos">
              <div className="muted" style={{ fontSize: 12 }}>Pago</div>
              <strong>{detalle.formaPagoId ? nombreForma(detalle.formaPagoId) : (detalle.fechaVencimiento ?? detalle.fecha) > detalle.fecha ? "Aplazado según el proveedor" : "Al contado"}</strong>
              <table className="tabla-plazos">
                <tbody>
                  {(detalle.vencimientos?.length ? detalle.vencimientos : [{ numero: 1, fecha: detalle.fechaVencimiento ?? detalle.fecha, importe: detalle.total }]).map((v, _i, todos) => (
                    <tr key={v.numero}>
                      <td>{todos.length > 1 ? `Plazo ${v.numero}` : "Vence"}</td>
                      <td>{fecha(v.fecha)}</td>
                      <td className="num">{eur(v.importe)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div style={{ minWidth: 240 }}>
              <Tot etiqueta={detalle.documentoExpedido === "ReciboCompensacion" ? "Precio" : "Base imponible"} valor={eur(detalle.baseImponible)} />
              <Tot etiqueta={`${detalle.documentoExpedido === "ReciboCompensacion" ? "Compensación" : nombreImpuesto([detalle.codigoIva])} (${detalle.porcentajeIva}%)`} valor={eur(detalle.cuotaIva)} />
              {detalle.retencionIrpf > 0 && <Tot etiqueta={`Retención IRPF (${detalle.porcentajeIrpf}%)`} valor={`−${eur(detalle.retencionIrpf)}`} />}
              <Tot etiqueta="Total" valor={eur(detalle.total)} fuerte />
            </div>
          </div>
          <CentrosDocumento partes={centrosDetalle} />
          {detalle.estado !== "Anulado" && (
            <div style={{ marginTop: 18, display: "flex", justifyContent: "flex-end", gap: 8 }}>
              <button className="btn small secondary" onClick={anular} style={{ color: "var(--neg)" }}>Anular gasto</button>
              <button className="btn small" onClick={() => abrirEdicion(detalle)}>Editar</button>
            </div>
          )}
        </Modal>
      )}

      {detalle && edicion && (
        <Modal titulo="Editar gasto" onGuardar={guardarEdicion} onCerrar={() => setEdicion(null)}>
          <label htmlFor="eg_concepto">Concepto</label>
          <input id="eg_concepto" value={edicion.concepto} onChange={(e) => setEdicion({ ...edicion, concepto: e.target.value })} />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="eg_num">{detalle.documentoExpedido ? `Nº ${detalle.documentoExpedido === "Autofactura" ? "de la autofactura" : "del recibo"}` : "Nº factura del proveedor"}</label>
              <input id="eg_num" maxLength={60} value={edicion.numeroFacturaProveedor} disabled={!!detalle.documentoExpedido} onChange={(e) => setEdicion({ ...edicion, numeroFacturaProveedor: e.target.value })} />
            </div>
            <div>
              <label htmlFor="eg_fecha">{detalle.documentoExpedido ? "Fecha" : "Fecha de la factura"}</label>
              <input id="eg_fecha" type="date" value={edicion.fecha} disabled={!!detalle.documentoExpedido} onChange={(e) => setEdicion({ ...edicion, fecha: e.target.value })} />
            </div>
          </div>
          {detalle.documentoExpedido && (
            <>
              <label htmlFor="eg_lugar">Lugar de la entrega</label>
              <input id="eg_lugar" maxLength={120} value={edicion.lugarOperacion} onChange={(e) => setEdicion({ ...edicion, lugarOperacion: e.target.value })} />
              <p className="nota-campo">El número y la fecha los fija la serie de la empresa: para cambiarlos, anula el gasto y regístralo de nuevo.</p>
            </>
          )}
          <label htmlFor="eg_forma">Forma de pago</label>
          <select id="eg_forma" value={edicion.formaPagoId} onChange={(e) => setEdicion({ ...edicion, formaPagoId: e.target.value })}>
            <option value="">Sin forma de pago (vence según el proveedor o al contado)</option>
            {formasElegibles(edicion.formaPagoId).map((f) => (<option key={f.id} value={f.id}>{f.nombre}</option>))}
          </select>
          <p className="nota-campo">Al cambiar la fecha o la forma de pago se recalculan los plazos.</p>
          <label htmlFor="eg_nif">NIF del proveedor</label>
          <input id="eg_nif" maxLength={20} value={edicion.proveedorNif} onChange={(e) => setEdicion({ ...edicion, proveedorNif: e.target.value })} disabled={!!nifDe(porId.get(detalle.proveedorId ?? ""))} />
          {detalle.porcentajeIrpf > 0 && (
            <>
              <label htmlFor="eg_clave">Clave de retención</label>
              <select id="eg_clave" value={edicion.claveRetencion} onChange={(e) => setEdicion({ ...edicion, claveRetencion: e.target.value })}>
                <option value="">G01 (por defecto)</option>
                {claves.map((c) => (<option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre}</option>))}
              </select>
            </>
          )}
        </Modal>
      )}

      {creando && (
        <Modal titulo="Nuevo gasto" onGuardar={guardar} onCerrar={() => setCreando(false)} textoGuardar="Registrar gasto">
          <label htmlFor="g_concepto">Concepto</label>
          <input id="g_concepto" value={form.concepto} onChange={(e) => setForm({ ...form, concepto: e.target.value })} />
          <label htmlFor="g_prov">Proveedor</label>
          <select id="g_prov" value={form.proveedorId} onChange={(e) => elegirProveedor(e.target.value)}>
            <option value="">Otro, sin ficha</option>
            {proveedores.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
          </select>
          {!form.proveedorId && (
            <>
              <label htmlFor="g_provtxt">Nombre del proveedor</label>
              <input id="g_provtxt" value={form.proveedorTexto} onChange={(e) => setForm({ ...form, proveedorTexto: e.target.value })} />
            </>
          )}
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            {documentoAlta ? (
              <div>
                <label htmlFor="g_doc">Documento</label>
                <input id="g_doc" disabled value={nombreDocumento(documentoAlta)} />
              </div>
            ) : (
              <div>
                <label htmlFor="g_num">Nº factura del proveedor</label>
                <input id="g_num" maxLength={60} value={form.numeroFacturaProveedor} onChange={(e) => setForm({ ...form, numeroFacturaProveedor: e.target.value })} />
              </div>
            )}
            <div>
              <label htmlFor="g_nif">NIF del proveedor</label>
              <input id="g_nif" maxLength={20} value={nifFicha || form.proveedorNif} disabled={!!nifFicha} onChange={(e) => setForm({ ...form, proveedorNif: e.target.value })} />
            </div>
          </div>
          {documentoAlta && (
            <>
              <label htmlFor="g_lugar">Lugar de la entrega</label>
              <input id="g_lugar" maxLength={120} value={form.lugarOperacion} onChange={(e) => setForm({ ...form, lugarOperacion: e.target.value })} />
              <p className="nota-campo">
                {documentoAlta === "ReciboCompensacion"
                  ? "Está en el REAGP y no factura: la empresa le expide el recibo de compensación con su serie al registrar, para que lo firme. Sin lugar, el de su población."
                  : "Hay acuerdo de autofacturación: la empresa expide su factura con la serie de autofacturas al registrar. Sin lugar, el de su población."}
              </p>
            </>
          )}
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="g_base">{documentoAlta === "ReciboCompensacion" ? "Precio (€)" : "Base (€)"}</label>
              <input id="g_base" type="number" step="0.01" value={form.baseImponible} onChange={(e) => setForm({ ...form, baseImponible: e.target.value })} />
            </div>
            <div>
              <label htmlFor="g_iva">{documentoAlta === "ReciboCompensacion" ? "Compensación" : "IVA"}</label>
              <select id="g_iva" value={form.codigoIva} onChange={(e) => setForm({ ...form, codigoIva: e.target.value })}>
                {opcionesIva.map((im) => (<option key={im.codigo} value={im.codigo}>{etiquetaIva(im)}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="g_irpf">IRPF (%)</label>
              <input id="g_irpf" type="number" value={form.porcentajeIrpf} onChange={(e) => setForm({ ...form, porcentajeIrpf: e.target.value })} />
            </div>
          </div>
          {Number(form.porcentajeIrpf) > 0 && (
            <>
              <label htmlFor="g_clave">Clave de retención</label>
              <select id="g_clave" value={form.claveRetencion} onChange={(e) => setForm({ ...form, claveRetencion: e.target.value })}>
                <option value="">G01 (por defecto)</option>
                {claves.map((c) => (<option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre}</option>))}
              </select>
            </>
          )}
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="g_fecha">{documentoAlta ? "Fecha de la compra" : "Fecha de la factura"}</label>
              <input id="g_fecha" type="date" value={form.fecha} onChange={(e) => setForm({ ...form, fecha: e.target.value })} />
            </div>
            <div>
              <label htmlFor="g_forma">Forma de pago</label>
              <select id="g_forma" value={form.formaPagoId} onChange={(e) => setForm({ ...form, formaPagoId: e.target.value })}>
                <option value="">{form.proveedorId ? `La del proveedor (${comoVence()})` : "Al contado"}</option>
                {formasElegibles(form.formaPagoId).map((f) => (<option key={f.id} value={f.id}>{f.nombre}</option>))}
              </select>
            </div>
            {centros.length > 0 && (
              <div>
                <label htmlFor="g_centro">Centro de coste</label>
                <SelectorCentroCoste id="g_centro" centros={centros} valor={form.centroCosteId} onCambio={(centroCosteId) => setForm({ ...form, centroCosteId })} vacio="Sin centro de coste" />
              </div>
            )}
          </div>
        </Modal>
      )}
    </div>
  );
}

/** «21 %» para los tipos ordinarios; el nombre para los demás (INTRA, ISP, REAGP…), que no se distinguen por el %. */
function etiquetaIva(im: Impuesto) {
  if (im.nombre === im.codigo) return im.codigo;
  return /^IVA\d+$/.test(im.codigo) ? `${im.porcentaje}%` : `${im.codigo} · ${im.nombre}`;
}

function Tot({ etiqueta, valor, fuerte }: { etiqueta: string; valor: string; fuerte?: boolean }) {
  return (
    <div style={{ display: "flex", justifyContent: "space-between", padding: "6px 0", borderTop: fuerte ? "1px solid var(--line)" : undefined, fontWeight: fuerte ? 750 : 400 }}>
      <span className={fuerte ? undefined : "muted"}>{etiqueta}</span>
      <span>{valor}</span>
    </div>
  );
}
