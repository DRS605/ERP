import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha, cantidad, eurPrecio } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface LineaPedido {
  id: string; productoId: string | null; descripcion: string; cantidad: number; precioUnitario: number;
  importe: number; cantidadRecibida: number; cantidadFacturada: number; pendienteRecibir: number;
}
interface Pedido {
  id: string; estado: string; ejercicio: number; numero: number; numeroCompleto: string;
  proveedorId: string | null; proveedorTexto: string; fecha: string; solicitudOrigenId: string | null;
  total: number; recibidoCompleto: boolean; lineas: LineaPedido[];
  /** Gastos (facturas del proveedor) que han facturado el pedido, del primero al último. */
  gastoIds?: string[];
  /** Si hay algo por facturar: lo recibido sin facturar o, si no hay recepciones, el pedido entero. */
  hayQueFacturar?: boolean;
}
interface Proveedor { id: string; nombre: string; }
interface Producto { id: string; referencia: string; nombre: string; precioCompra?: number; }
interface Almacen { id: string; nombre: string; }
interface Impuesto { codigo: string; nombre: string; porcentaje: number; }
interface FacturaForm { numeroFacturaProveedor: string; fechaFactura: string; codigoIva: string; porcentajeIrpf: string; }
interface LineaForm { productoId: string; descripcion: string; cantidad: string; precioUnitario: string; }

const hoy = () => new Date().toISOString().slice(0, 10);
const lineaVacia = (): LineaForm => ({ productoId: "", descripcion: "", cantidad: "1", precioUnitario: "" });

/** Con alguna recepción, la factura cubre solo lo recibido y aún sin facturar. */
function conRecepciones(p: Pedido) {
  return p.lineas.some((l) => l.cantidadRecibida > 0);
}

function estadoPill(e: string) {
  const map: Record<string, string> = { Borrador: "", Confirmado: "ok", Recibido: "ok", Facturado: "ok", Cancelado: "err", PendienteAprobacion: "" };
  const txt: Record<string, string> = { PendienteAprobacion: "Pend. aprobación" };
  return <span className={`pill ${map[e] ?? ""}`}>{txt[e] ?? e}</span>;
}

export function PedidosCompra() {
  const toast = useToast();
  const [pedidos, setPedidos] = useState<Pedido[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [productos, setProductos] = useState<Producto[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [error, setError] = useState("");

  const [nuevo, setNuevo] = useState(false);
  const [cab, setCab] = useState({ proveedorId: "", proveedorTexto: "", fecha: hoy() });
  const [lineas, setLineas] = useState<LineaForm[]>([lineaVacia()]);

  const [detalle, setDetalle] = useState<Pedido | null>(null);
  const [recibir, setRecibir] = useState<Pedido | null>(null);
  const [facturando, setFacturando] = useState<Pedido | null>(null);
  const [facForm, setFacForm] = useState<FacturaForm>({ numeroFacturaProveedor: "", fechaFactura: hoy(), codigoIva: "IVA21", porcentajeIrpf: "0" });
  const [impuestos, setImpuestos] = useState<Impuesto[]>([]);
  const [recForm, setRecForm] = useState<{ almacenId: string; referencia: string; lineas: Record<string, { cantidad: string; lote: string }> }>({ almacenId: "", referencia: "", lineas: {} });

  const cargar = useCallback(() => {
    api.get<Pedido[]>("/compras/pedidos").then(setPedidos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    cargar();
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
    api.get<Almacen[]>("/inventario/almacenes").then(setAlmacenes).catch(() => setAlmacenes([]));
    api.get<Impuesto[]>("/impuestos").then(setImpuestos).catch(() => setImpuestos([]));
  }, [cargar]);

  const nombreProv = useMemo(() => new Map(proveedores.map((p) => [p.id, p.nombre])), [proveedores]);
  const quienEs = (p: Pedido) => p.proveedorTexto || (p.proveedorId ? nombreProv.get(p.proveedorId) ?? "Proveedor" : "—");
  const prodMap = useMemo(() => new Map(productos.map((p) => [p.id, p])), [productos]);

  function setLinea(i: number, campo: keyof LineaForm, valor: string) {
    setLineas((prev) => {
      const next = [...prev];
      next[i] = { ...next[i], [campo]: valor };
      if (campo === "productoId" && valor) {
        const p = prodMap.get(valor);
        if (p) { next[i].descripcion = p.nombre; if (p.precioCompra != null) next[i].precioUnitario = String(p.precioCompra); }
      }
      return next;
    });
  }
  const totalNuevo = useMemo(() => lineas.reduce((s, l) => s + (Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0), 0), [lineas]);

  async function crear() {
    const utiles = lineas.filter((l) => l.descripcion.trim() && Number(l.cantidad) > 0);
    if (utiles.length === 0) { toast("Añade al menos una línea.", "err"); return; }
    const r = await api.post<Pedido>("/compras/pedidos", {
      proveedorId: cab.proveedorId || null,
      proveedorTexto: cab.proveedorId ? null : cab.proveedorTexto.trim() || null,
      fecha: cab.fecha || null,
      lineas: utiles.map((l) => ({ productoId: l.productoId || null, descripcion: l.descripcion.trim(), cantidad: Number(l.cantidad) || 0, precioUnitario: Number(l.precioUnitario) || 0 })),
    }).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false); setCab({ proveedorId: "", proveedorTexto: "", fecha: hoy() }); setLineas([lineaVacia()]);
    toast("Pedido creado.", "ok"); cargar();
  }

  async function accion(p: Pedido, verbo: "confirmar" | "cancelar") {
    const r = await api.post<Pedido>(`/compras/pedidos/${p.id}/${verbo}`).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    toast(verbo === "confirmar" ? "Pedido confirmado." : "Pedido cancelado.", "ok");
    setDetalle(null); cargar();
  }
  function abrirFacturar(p: Pedido) {
    setFacForm({ numeroFacturaProveedor: "", fechaFactura: hoy(), codigoIva: "IVA21", porcentajeIrpf: "0" });
    setFacturando(p); setDetalle(null);
  }
  async function facturar() {
    if (!facturando) return;
    // El error lo muestra el propio diálogo (Modal) y lo deja abierto para corregir.
    await api.post<Pedido>(`/compras/pedidos/${facturando.id}/facturar`, {
      codigoIva: facForm.codigoIva,
      porcentajeIrpf: Number(facForm.porcentajeIrpf) || 0,
      numeroFacturaProveedor: facForm.numeroFacturaProveedor.trim() || null,
      fechaFactura: facForm.fechaFactura || null,
    });
    toast("Pedido facturado.", "ok"); setFacturando(null); cargar();
  }
  function abrirRecibir(p: Pedido) {
    const l: Record<string, { cantidad: string; lote: string }> = {};
    for (const li of p.lineas) l[li.id] = { cantidad: String(li.pendienteRecibir), lote: "" };
    setRecForm({ almacenId: almacenes[0]?.id ?? "", referencia: "", lineas: l });
    setRecibir(p); setDetalle(null);
  }
  async function confirmarRecepcion() {
    if (!recibir) return;
    const ls = Object.entries(recForm.lineas).filter(([, v]) => (Number(v.cantidad) || 0) > 0).map(([lineaPedidoId, v]) => ({ lineaPedidoId, cantidad: Number(v.cantidad) || 0, lote: v.lote.trim() || null }));
    if (ls.length === 0) { toast("Indica cantidades a recibir.", "err"); return; }
    const r = await api.post(`/compras/pedidos/${recibir.id}/recibir`, { lineas: ls, almacenId: recForm.almacenId || null, referencia: recForm.referencia.trim() || null, fecha: hoy() })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    toast("Mercancía recibida.", "ok"); setRecibir(null); cargar();
  }

  const cols: Columna<Pedido>[] = [
    { clave: "num", titulo: "Nº", render: (p) => <strong className="mono">{p.numeroCompleto}</strong> },
    { clave: "prov", titulo: "Proveedor", render: (p) => quienEs(p) },
    { clave: "fecha", titulo: "Fecha", render: (p) => fecha(p.fecha) },
    { clave: "total", titulo: "Total", numerica: true, render: (p) => <strong>{eur(p.total)}</strong> },
    { clave: "estado", titulo: "Estado", render: (p) => estadoPill(p.estado) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Pedidos de compra</h1>
        <button className="btn" onClick={() => setNuevo(true)}>Nuevo pedido</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {pedidos === null && !error && <p className="muted">Cargando…</p>}
      {pedidos && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={cols} filas={pedidos} claveFila={(p) => p.id} onFila={setDetalle} vacio="No hay pedidos de compra." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nuevo pedido de compra" onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Crear pedido">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pc_prov">Proveedor</label>
              <select id="pc_prov" value={cab.proveedorId} onChange={(e) => setCab({ ...cab, proveedorId: e.target.value })}>
                <option value="">— Escribir proveedor —</option>
                {proveedores.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
              </select>
              {!cab.proveedorId && <input style={{ marginTop: 6 }} value={cab.proveedorTexto} onChange={(e) => setCab({ ...cab, proveedorTexto: e.target.value })} placeholder="Nombre del proveedor" />}
            </div>
            <div>
              <label htmlFor="pc_fecha">Fecha</label>
              <input id="pc_fecha" type="date" value={cab.fecha} onChange={(e) => setCab({ ...cab, fecha: e.target.value })} />
            </div>
          </div>
          <div style={{ marginTop: 12, marginBottom: 6, display: "flex", justifyContent: "space-between", alignItems: "center" }}>
            <strong>Líneas</strong>
            <button className="btn small secondary" onClick={() => setLineas([...lineas, lineaVacia()])}>Añadir línea</button>
          </div>
          {lineas.map((l, i) => (
            <div key={i} style={{ display: "grid", gridTemplateColumns: "2fr 1fr 1fr auto", gap: 8, marginBottom: 8, alignItems: "end" }}>
              <div>
                {i === 0 && <label htmlFor={`l_desc_${i}`}>Artículo / descripción</label>}
                <select value={l.productoId} onChange={(e) => setLinea(i, "productoId", e.target.value)} style={{ marginBottom: 4 }}>
                  <option value="">— Libre —</option>
                  {productos.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
                </select>
                <input id={`l_desc_${i}`} value={l.descripcion} onChange={(e) => setLinea(i, "descripcion", e.target.value)} placeholder="Descripción" />
              </div>
              <div>
                {i === 0 && <label>Cantidad</label>}
                <input type="number" step="0.001" value={l.cantidad} onChange={(e) => setLinea(i, "cantidad", e.target.value)} aria-label={`Cantidad línea ${i + 1}`} />
              </div>
              <div>
                {i === 0 && <label>Precio</label>}
                <input type="number" step="0.0001" value={l.precioUnitario} onChange={(e) => setLinea(i, "precioUnitario", e.target.value)} aria-label={`Precio línea ${i + 1}`} />
              </div>
              <button className="btn small ghost" onClick={() => setLineas(lineas.filter((_, j) => j !== i))} disabled={lineas.length === 1} aria-label={`Quitar línea ${i + 1}`}>✕</button>
            </div>
          ))}
          <div style={{ textAlign: "right", fontWeight: 700, marginTop: 8 }}>Total: {eur(totalNuevo)}</div>
        </Modal>
      )}

      {detalle && (
        <Modal titulo={`Pedido ${detalle.numeroCompleto}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span>{estadoPill(detalle.estado)} <span className="muted">· {quienEs(detalle)} · {fecha(detalle.fecha)}</span></span>
            <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
              {detalle.estado === "Borrador" && <button className="btn small" onClick={() => accion(detalle, "confirmar")}>Confirmar</button>}
              {(detalle.estado === "Confirmado" || detalle.estado === "Recibido" || detalle.estado === "Facturado") && !detalle.recibidoCompleto && <button className="btn small" onClick={() => abrirRecibir(detalle)}>Recibir</button>}
              {detalle.hayQueFacturar && <button className="btn small secondary" onClick={() => abrirFacturar(detalle)}>{conRecepciones(detalle) ? "Facturar lo recibido" : "Facturar"}</button>}
              {detalle.estado !== "Cancelado" && detalle.estado !== "Facturado" && <button className="btn small ghost" onClick={() => accion(detalle, "cancelar")}>Cancelar</button>}
            </div>
          </div>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "6px 8px" }}>Descripción</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Cantidad</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Recibido</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Facturado</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Precio</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Importe</th>
              </tr>
            </thead>
            <tbody>
              {detalle.lineas.map((l) => (
                <tr key={l.id} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "6px 8px" }}>{l.descripcion}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(l.cantidad)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(l.cantidadRecibida)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(l.cantidadFacturada)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{eurPrecio(l.precioUnitario)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{eur(l.importe)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <div style={{ textAlign: "right", fontWeight: 700, marginTop: 10 }}>Total: {eur(detalle.total)}</div>
        </Modal>
      )}

      {facturando && (
        <Modal titulo={`Facturar · ${facturando.numeroCompleto}`} onGuardar={facturar} onCerrar={() => setFacturando(null)} textoGuardar="Registrar factura">
          <p style={{ margin: "0 0 12px" }}>
            {conRecepciones(facturando)
              ? "Se factura lo recibido con albarán que aún no está facturado. Lo que falte por llegar se facturará cuando se reciba."
              : "Aún no hay recepciones: se factura el pedido completo."}
          </p>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="fac_num">Nº factura del proveedor</label>
              <input id="fac_num" maxLength={60} value={facForm.numeroFacturaProveedor} onChange={(e) => setFacForm({ ...facForm, numeroFacturaProveedor: e.target.value })} />
            </div>
            <div>
              <label htmlFor="fac_fecha">Fecha de la factura</label>
              <input id="fac_fecha" type="date" value={facForm.fechaFactura} onChange={(e) => setFacForm({ ...facForm, fechaFactura: e.target.value })} />
            </div>
            <div>
              <label htmlFor="fac_iva">IVA</label>
              <select id="fac_iva" value={facForm.codigoIva} onChange={(e) => setFacForm({ ...facForm, codigoIva: e.target.value })}>
                {(impuestos.length ? impuestos : [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }]).map((im) => (<option key={im.codigo} value={im.codigo}>{im.nombre} ({im.porcentaje}%)</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="fac_irpf">IRPF (%)</label>
              <input id="fac_irpf" type="number" value={facForm.porcentajeIrpf} onChange={(e) => setFacForm({ ...facForm, porcentajeIrpf: e.target.value })} />
            </div>
          </div>
        </Modal>
      )}

      {recibir && (
        <Modal titulo={`Recibir · ${recibir.numeroCompleto}`} onGuardar={confirmarRecepcion} onCerrar={() => setRecibir(null)} textoGuardar="Registrar recepción">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12, marginBottom: 10 }}>
            <div>
              <label htmlFor="rec_alm">Almacén</label>
              <select id="rec_alm" value={recForm.almacenId} onChange={(e) => setRecForm({ ...recForm, almacenId: e.target.value })}>
                <option value="">— Sin almacén —</option>
                {almacenes.map((a) => (<option key={a.id} value={a.id}>{a.nombre}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="rec_ref">Referencia (albarán)</label>
              <input id="rec_ref" value={recForm.referencia} onChange={(e) => setRecForm({ ...recForm, referencia: e.target.value })} />
            </div>
          </div>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "6px 8px" }}>Descripción</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Pendiente</th>
                <th style={{ padding: "6px 8px", textAlign: "right" }}>Recibir</th>
                <th style={{ padding: "6px 8px" }}>Lote</th>
              </tr>
            </thead>
            <tbody>
              {recibir.lineas.filter((l) => l.pendienteRecibir > 0).map((l) => (
                <tr key={l.id} style={{ borderTop: "1px solid var(--line)" }}>
                  <td style={{ padding: "6px 8px" }}>{l.descripcion}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{cantidad(l.pendienteRecibir)}</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>
                    <input type="number" step="0.001" style={{ width: 90, textAlign: "right" }} value={recForm.lineas[l.id]?.cantidad ?? ""} aria-label={`Recibir ${l.descripcion}`}
                      onChange={(e) => setRecForm({ ...recForm, lineas: { ...recForm.lineas, [l.id]: { ...recForm.lineas[l.id], cantidad: e.target.value } } })} />
                  </td>
                  <td style={{ padding: "6px 8px" }}>
                    <input style={{ width: 110 }} value={recForm.lineas[l.id]?.lote ?? ""} aria-label={`Lote ${l.descripcion}`}
                      onChange={(e) => setRecForm({ ...recForm, lineas: { ...recForm.lineas, [l.id]: { ...recForm.lineas[l.id], lote: e.target.value } } })} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </Modal>
      )}
    </div>
  );
}
