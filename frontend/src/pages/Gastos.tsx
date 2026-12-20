import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { fechaIso } from "../lib/tabla";
import { Modal } from "../components/Modal";
import { ivaDeCompra, ivasDeCompra, type TipoIvaEmpresa } from "../lib/regimenIva";
import type { RegimenIvaProveedor } from "../lib/tipos";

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
}
interface FormaPago { id: string; nombre: string; activo: boolean; generaVencimiento: boolean; resumenPlazos?: string; }
/** Condiciones del proveedor en la empresa activa (las que deciden cómo vence un gasto suyo sin forma indicada). */
interface CondicionesProveedor { formaPagoId: string | null; diasVencimiento: number; diasPago: number[]; }
interface Impuesto { codigo: string; nombre: string; porcentaje: number; }
interface ClaveRetencion { codigo: string; nombre: string; modelo: number; }

const ESTADOS: Record<string, { texto: string; clase: string }> = {
  Registrado: { texto: "Registrado", clase: "ok" },
  PendienteAprobacion: { texto: "Pendiente de aprobación", clase: "warn" },
  Anulado: { texto: "Anulado", clase: "err" },
};
const nifDe = (p?: Proveedor) => (p?.nifFiscal || p?.nifIva || "").trim();

const IVA_FALLBACK: Impuesto[] = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21 },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 },
  { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4 },
  { codigo: "IVA0", nombre: "Exento", porcentaje: 0 },
];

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
}
interface FormEdicion {
  concepto: string;
  fecha: string;
  numeroFacturaProveedor: string;
  proveedorNif: string;
  claveRetencion: string;
  formaPagoId: string;
}
const hoy = () => new Date().toISOString().slice(0, 10);
const vacio = (): Form => ({ concepto: "", proveedorId: "", proveedorTexto: "", proveedorNif: "", numeroFacturaProveedor: "", baseImponible: "", codigoIva: "IVA21", porcentajeIrpf: "0", claveRetencion: "", fecha: hoy(), formaPagoId: "" });
const listaDias = (dias: number[]) => (dias.length > 1 ? `${dias.slice(0, -1).join(", ")} y ${dias[dias.length - 1]}` : String(dias[0] ?? ""));

export function Gastos() {
  const toast = useToast();
  const [gastos, setGastos] = useState<Gasto[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [impuestos, setImpuestos] = useState<Impuesto[]>(IVA_FALLBACK);
  const [tiposIva, setTiposIva] = useState<TipoIvaEmpresa[]>([]);
  const [claves, setClaves] = useState<ClaveRetencion[]>([]);
  const [edicion, setEdicion] = useState<FormEdicion | null>(null);
  const [error, setError] = useState("");
  const [creando, setCreando] = useState(false);
  const [detalle, setDetalle] = useState<Gasto | null>(null);
  const [form, setForm] = useState<Form>(vacio());
  const [formas, setFormas] = useState<FormaPago[]>([]);
  const [condiciones, setCondiciones] = useState<CondicionesProveedor | null>(null);

  const cargar = useCallback(() => {
    api.get<Gasto[]>("/gastos").then(setGastos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
    api.get<Impuesto[]>("/impuestos").then((i) => setImpuestos(i.length ? i : IVA_FALLBACK)).catch(() => setImpuestos(IVA_FALLBACK));
    // El catálogo de la empresa trae también los tipos de los regímenes especiales (INTRA, ISP, REAGP…).
    api.get<TipoIvaEmpresa[]>("/tipos-iva").then((t) => setTiposIva(Array.isArray(t) ? t : [])).catch(() => setTiposIva([]));
    api.get<ClaveRetencion[]>("/impuestos/claves-retencion").then(setClaves).catch(() => setClaves([]));
    api.get<FormaPago[]>("/formas-pago?uso=pagos").then((f) => setFormas(Array.isArray(f) ? f : [])).catch(() => setFormas([]));
  }, []);

  const porId = useMemo(() => new Map(proveedores.map((p) => [p.id, p])), [proveedores]);
  const opcionesIva = useMemo(() => {
    const catalogo = ivasDeCompra(tiposIva);
    const lista: Impuesto[] = catalogo.length ? catalogo : impuestos;
    return lista.some((i) => i.codigo === form.codigoIva) ? lista : [...lista, { codigo: form.codigoIva, nombre: form.codigoIva, porcentaje: 0 }];
  }, [tiposIva, impuestos, form.codigoIva]);
  const quienEs = (g: Gasto) => g.proveedorTexto || (g.proveedorId ? porId.get(g.proveedorId)?.nombre ?? "Proveedor" : "—");
  const nifFicha = nifDe(porId.get(form.proveedorId));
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

  function abrirNuevo() {
    setForm(vacio());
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
      codigoIva: p ? ivaDeCompra(p, tiposIva) ?? vacio().codigoIva : form.codigoIva,
      porcentajeIrpf: p ? String(p.porcentajeIrpfDefecto ?? 0) : form.porcentajeIrpf,
      claveRetencion: p ? p.claveRetencion ?? "" : form.claveRetencion,
    });
  }
  async function guardar() {
    const irpf = Number(form.porcentajeIrpf) || 0;
    await api.post("/gastos", {
      concepto: form.concepto.trim(),
      baseImponible: Number(form.baseImponible) || 0,
      proveedorId: form.proveedorId || null,
      proveedorTexto: form.proveedorId ? null : form.proveedorTexto.trim() || null,
      proveedorNif: form.proveedorNif.trim() || null,
      numeroFacturaProveedor: form.numeroFacturaProveedor.trim() || null,
      codigoIva: form.codigoIva,
      porcentajeIrpf: irpf,
      claveRetencion: irpf > 0 ? form.claveRetencion || null : null,
      fecha: form.fecha || null,
      formaPagoId: form.formaPagoId || null,
    });
    setCreando(false);
    toast("Gasto registrado.", "ok");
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
    });
  }
  async function guardarEdicion() {
    if (!detalle || !edicion) return;
    // PUT parcial: solo viajan los campos de esta pantalla; el proveedor y los importes se conservan.
    const cuerpo: Record<string, unknown> = {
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
          {g.numeroFacturaProveedor && <div className="muted" style={{ fontSize: 12 }}>Fra. {g.numeroFacturaProveedor}</div>}
        </div>
      ),
    },
    { clave: "base", titulo: "Base", suma: (t) => eur(t), numerica: true, render: (g) => eur(g.baseImponible) },
    { clave: "iva", titulo: "IVA", numerica: true, render: (g) => `${g.porcentajeIva}%` },
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (g) => <strong>{eur(g.total)}</strong> },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (g) => <span className={`pill ${ESTADOS[g.estado]?.clase ?? "ok"}`}>{ESTADOS[g.estado]?.texto ?? g.estado}</span> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Gastos</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nuevo gasto</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {gastos === null && !error && <p className="muted">Cargando…</p>}
      {gastos && (
        <div className="tarjeta-lista">
          <DataTable nombres={["gasto", "gastos"]} columnas={columnas} filas={gastos} claveFila={(g) => g.id} onFila={setDetalle} vacio="Aún no hay gastos." />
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
              <div className="muted" style={{ fontSize: 12 }}>Factura del proveedor</div>
              <strong>{detalle.numeroFacturaProveedor ?? <span style={{ color: "var(--neg)" }}>Sin número</span>}</strong>
              <div style={{ fontSize: 12.5 }}>{fecha(detalle.fecha)}</div>
            </div>
          </div>
          <p style={{ marginTop: 10 }}>{detalle.concepto}</p>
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
              <Tot etiqueta="Base imponible" valor={eur(detalle.baseImponible)} />
              <Tot etiqueta={`IVA (${detalle.porcentajeIva}%)`} valor={eur(detalle.cuotaIva)} />
              {detalle.retencionIrpf > 0 && <Tot etiqueta={`Retención IRPF (${detalle.porcentajeIrpf}%)`} valor={`−${eur(detalle.retencionIrpf)}`} />}
              <Tot etiqueta="Total" valor={eur(detalle.total)} fuerte />
            </div>
          </div>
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
              <label htmlFor="eg_num">Nº factura del proveedor</label>
              <input id="eg_num" maxLength={60} value={edicion.numeroFacturaProveedor} onChange={(e) => setEdicion({ ...edicion, numeroFacturaProveedor: e.target.value })} />
            </div>
            <div>
              <label htmlFor="eg_fecha">Fecha de la factura</label>
              <input id="eg_fecha" type="date" value={edicion.fecha} onChange={(e) => setEdicion({ ...edicion, fecha: e.target.value })} />
            </div>
          </div>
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
            <option value="">— Escribir proveedor —</option>
            {proveedores.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
          </select>
          {!form.proveedorId && (
            <input style={{ marginTop: 6 }} value={form.proveedorTexto} onChange={(e) => setForm({ ...form, proveedorTexto: e.target.value })} placeholder="Nombre del proveedor" aria-label="Nombre del proveedor" />
          )}
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="g_num">Nº factura del proveedor</label>
              <input id="g_num" maxLength={60} value={form.numeroFacturaProveedor} onChange={(e) => setForm({ ...form, numeroFacturaProveedor: e.target.value })} />
            </div>
            <div>
              <label htmlFor="g_nif">NIF del proveedor</label>
              <input id="g_nif" maxLength={20} value={nifFicha || form.proveedorNif} disabled={!!nifFicha} onChange={(e) => setForm({ ...form, proveedorNif: e.target.value })} />
            </div>
          </div>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="g_base">Base (€)</label>
              <input id="g_base" type="number" step="0.01" value={form.baseImponible} onChange={(e) => setForm({ ...form, baseImponible: e.target.value })} />
            </div>
            <div>
              <label htmlFor="g_iva">IVA</label>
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
              <label htmlFor="g_fecha">Fecha de la factura</label>
              <input id="g_fecha" type="date" value={form.fecha} onChange={(e) => setForm({ ...form, fecha: e.target.value })} />
            </div>
            <div>
              <label htmlFor="g_forma">Forma de pago</label>
              <select id="g_forma" value={form.formaPagoId} onChange={(e) => setForm({ ...form, formaPagoId: e.target.value })}>
                <option value="">{form.proveedorId ? `La del proveedor (${comoVence()})` : "Al contado"}</option>
                {formasElegibles(form.formaPagoId).map((f) => (<option key={f.id} value={f.id}>{f.nombre}</option>))}
              </select>
            </div>
          </div>
        </Modal>
      )}
    </div>
  );
}

/** «21 %» para los tipos ordinarios; el nombre para los demás (INTRA, ISP, REAGP…), que no se distinguen por el %. */
function etiquetaIva(im: Impuesto) {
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
