import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha, cantidad, eurPrecio } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { INCOTERMS, PORTES_COMPRA } from "../lib/comercioExterior";
import { etiquetaImpuesto, impuestosDeCompra, useImpuestos } from "../lib/impuestos";
import { SelectorIva } from "../components/SelectorIva";
import { ivasDeCompra, type TipoIvaEmpresa } from "../lib/regimenIva";
import type { CondicionPortes, Opcion, Proveedor } from "../lib/tipos";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { cantidadCon, mismaUnidad, useUnidades } from "../lib/unidades";
import { LectorCodigos } from "../components/LectorCodigos";
import { SelectorUnidad } from "../components/SelectorUnidad";

interface LineaPedido {
  id: string; productoId: string | null; descripcion: string; cantidad: number; precioUnitario: number;
  importe: number; cantidadRecibida: number; cantidadFacturada: number; pendienteRecibir: number;
  /** Unidad en la que se pide y las unidades base que contenía al pedirla. */
  unidad?: string | null; factorUnidad?: number;
}
interface Pedido {
  id: string; estado: string; ejercicio: number; numero: number; numeroCompleto: string;
  proveedorId: string | null; proveedorTexto: string; fecha: string; solicitudOrigenId: string | null;
  total: number; recibidoCompleto: boolean; lineas: LineaPedido[];
  incoterm?: string | null; portes?: CondicionPortes; transportistaId?: string | null; transportistaNombre?: string | null; observaciones?: string | null;
  /** Gastos (facturas del proveedor) que han facturado el pedido, del primero al último. */
  gastoIds?: string[];
  /** Si hay algo por facturar: lo recibido sin facturar o, si no hay recepciones, el pedido entero. */
  hayQueFacturar?: boolean;
}
interface Producto {
  id: string; referencia: string; nombre: string; precioCompra?: number; seCompra?: boolean;
  unidad?: string; unidadCompra?: string | null; factorCompra?: number; unidades?: { unidad: string; factor: number }[] | null;
}
interface Almacen { id: string; nombre: string; }
/** Lo que se registraría al facturar ahora el pedido (GET /compras/pedidos/{id}/propuesta-factura). */
interface PropuestaFactura {
  porcentajeIrpf: number; base: number; cuota: number;
  impuestos: { codigoIva: string; nombre: string; porcentaje: number; base: number; cuota: number }[];
}
interface FacturaForm { numeroFacturaProveedor: string; fechaFactura: string; codigoIva: string; porcentajeIrpf: string; }
interface LineaForm { productoId: string; descripcion: string; cantidad: string; unidad: string; precioUnitario: string; }

const hoy = () => new Date().toISOString().slice(0, 10);
const lineaVacia = (): LineaForm => ({ productoId: "", descripcion: "", cantidad: "1", unidad: "", precioUnitario: "" });

/** Unidades en las que se puede pedir un artículo, con las unidades base que contiene cada una. */
function unidadesDe(p: Producto): { unidad: string; factor: number }[] {
  const lista = [{ unidad: p.unidad ?? "ud", factor: 1 }, ...(p.unidades ?? [])];
  if (p.unidadCompra && !lista.some((u) => mismaUnidad(u.unidad, p.unidadCompra))) lista.push({ unidad: p.unidadCompra, factor: p.factorCompra || 1 });
  return lista;
}
const factorDe = (p: Producto | undefined, unidad: string) => (p && unidadesDe(p).find((u) => mismaUnidad(u.unidad, unidad))?.factor) || 1;
const redondea4 = (n: number) => Math.round(n * 10000) / 10000;
/** Cantidad con su unidad; una línea antigua o libre puede no llevarla. */
const conUnidad = (n: number, l: LineaPedido) => cantidadCon(n, l.unidad);
interface CabeceraForm {
  proveedorId: string; proveedorTexto: string; fecha: string;
  incoterm: string; portes: CondicionPortes; transportistaId: string; observaciones: string;
}
const cabeceraVacia = (): CabeceraForm => ({ proveedorId: "", proveedorTexto: "", fecha: hoy(), incoterm: "", portes: "NoAplica", transportistaId: "", observaciones: "" });
const sumarDias = (iso: string, dias: number) => {
  const d = new Date(`${iso}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + dias);
  return d.toISOString().slice(0, 10);
};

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
  const [cab, setCab] = useState<CabeceraForm>(cabeceraVacia());
  const [transportistas, setTransportistas] = useState<Opcion[]>([]);
  const [tiposIva, setTiposIva] = useState<TipoIvaEmpresa[]>([]);
  const [lineas, setLineas] = useState<LineaForm[]>([lineaVacia()]);

  const [detalle, setDetalle] = useState<Pedido | null>(null);
  const [recibir, setRecibir] = useState<Pedido | null>(null);
  const [facturando, setFacturando] = useState<Pedido | null>(null);
  const [facForm, setFacForm] = useState<FacturaForm>({ numeroFacturaProveedor: "", fechaFactura: hoy(), codigoIva: "", porcentajeIrpf: "0" });
  const [propuesta, setPropuesta] = useState<PropuestaFactura | null>(null);
  const [errorPropuesta, setErrorPropuesta] = useState("");
  const { impuestos } = useImpuestos(facturando !== null);
  const unidades = useUnidades() ?? [];
  const [recForm, setRecForm] = useState<{ almacenId: string; referencia: string; lineas: Record<string, { cantidad: string; lote: string }> }>({ almacenId: "", referencia: "", lineas: {} });

  const cargar = useCallback(() => {
    api.get<Pedido[]>("/compras/pedidos").then(setPedidos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    cargar();
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
    api.get<Producto[]>("/productos").then(setProductos).catch(() => setProductos([]));
    api.get<Almacen[]>("/inventario/almacenes").then(setAlmacenes).catch(() => setAlmacenes([]));
    api.get<TipoIvaEmpresa[]>("/tipos-iva").then((t) => setTiposIva(Array.isArray(t) ? t : [])).catch(() => setTiposIva([]));
    api.get<Opcion[]>("/transportistas").then((t) => setTransportistas(Array.isArray(t) ? t : [])).catch(() => setTransportistas([]));
  }, [cargar]);

  const nombreProv = useMemo(() => new Map(proveedores.map((p) => [p.id, p.nombre])), [proveedores]);
  const fichaProv = useMemo(() => new Map(proveedores.map((p) => [p.id, p])), [proveedores]);
  const ficha = cab.proveedorId ? fichaProv.get(cab.proveedorId) : undefined;
  const opcionesIva = useMemo(() => {
    const catalogo = ivasDeCompra(tiposIva);
    return catalogo.length ? catalogo : impuestosDeCompra(impuestos);
  }, [tiposIva, impuestos]);
  // Base y cuota de cada tipo antes de registrar, para cotejarlas con la factura del proveedor.
  const idFacturando = facturando?.id;
  useEffect(() => {
    if (!idFacturando) return;
    let vivo = true;
    setErrorPropuesta("");
    api.get<PropuestaFactura>(`/compras/pedidos/${idFacturando}/propuesta-factura${facForm.codigoIva ? `?codigoIva=${encodeURIComponent(facForm.codigoIva)}` : ""}`)
      .then((p) => { if (vivo) setPropuesta(p); })
      .catch((e: Error) => { if (vivo) { setPropuesta(null); setErrorPropuesta(e.message); } });
    return () => { vivo = false; };
  }, [idFacturando, facForm.codigoIva]);
  // Cada tipo de IVA es un gasto y redondea su retención, como al registrar.
  const retencion = (propuesta?.impuestos ?? []).reduce((t, i) => t + Math.round(i.base * (Number(facForm.porcentajeIrpf) || 0)) / 100, 0);
  const nombreTransportista = (id: string) => transportistas.find((t) => t.id === id)?.nombre;

  /** Al elegir el proveedor, la cabecera toma sus condiciones de compra (se pueden cambiar en este pedido). */
  function elegirProveedor(id: string) {
    const p = fichaProv.get(id);
    setCab((c) => ({
      ...c,
      proveedorId: id,
      incoterm: p?.incoterm ?? "",
      portes: p?.portes ?? "NoAplica",
      transportistaId: p?.transportistaHabitualId ?? "",
      observaciones: p?.observacionesDocumentos ?? "",
    }));
  }
  const quienEs = (p: Pedido) => p.proveedorTexto || (p.proveedorId ? nombreProv.get(p.proveedorId) ?? "Proveedor" : "—");
  const prodMap = useMemo(() => new Map(productos.map((p) => [p.id, p])), [productos]);

  function setLinea(i: number, campo: keyof LineaForm, valor: string) {
    setLineas((prev) => {
      const next = [...prev];
      next[i] = { ...next[i], [campo]: valor };
      if (campo === "productoId" && valor) {
        const p = prodMap.get(valor);
        if (p) {
          // Se pide en la unidad de compra de la ficha y al precio de esa unidad: la ficha lo guarda por unidad base.
          next[i].descripcion = p.nombre;
          next[i].unidad = p.unidadCompra ?? p.unidad ?? "";
          if (p.precioCompra != null) next[i].precioUnitario = String(redondea4(p.precioCompra * factorDe(p, next[i].unidad)));
        }
      } else if (campo === "productoId") {
        next[i].unidad = "";
      }
      return next;
    });
  }
  /** Cambiar la unidad de la línea lleva el precio a la nueva: 1,50 € la caja de 6 son 0,25 € la botella. */
  function setUnidad(i: number, unidad: string) {
    setLineas((prev) => prev.map((l, j) => {
      if (j !== i) return l;
      const p = prodMap.get(l.productoId);
      const precio = Number(l.precioUnitario);
      const factor = factorDe(p, unidad) / factorDe(p, l.unidad);
      return { ...l, unidad, precioUnitario: p && l.precioUnitario !== "" && factor !== 1 ? String(redondea4(precio * factor)) : l.precioUnitario };
    }));
  }
  /** Un código leído añade su unidad (la caja, si es el de la caja) o la suma a la línea que ya la lleva. */
  function anadirLeido(leido: ArticuloLeido) {
    const p = leido.producto;
    const cantidadLeida = leido.cantidad / (leido.factor || 1);
    setLineas((prev) => {
      const suya = prev.findIndex((l) => l.productoId === p.id && mismaUnidad(l.unidad, leido.unidad));
      if (suya >= 0) return prev.map((l, j) => (j === suya ? { ...l, cantidad: String((Number(l.cantidad) || 0) + cantidadLeida) } : l));
      const nueva: LineaForm = {
        productoId: p.id, descripcion: p.nombre, cantidad: String(cantidadLeida), unidad: leido.unidad, precioUnitario: String(redondea4(p.precioCompra * (leido.factor || 1))),
      };
      const vacia = prev.findIndex((l) => !l.productoId && !l.descripcion.trim());
      return vacia >= 0 ? prev.map((l, j) => (j === vacia ? nueva : l)) : [...prev, nueva];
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
      // Vacío viaja vacío (no null) para que no se vuelva a tomar de la ficha lo que se ha quitado aquí.
      incoterm: cab.incoterm,
      portes: cab.portes,
      transportistaId: cab.transportistaId || null,
      observaciones: cab.observaciones.trim(),
      lineas: utiles.map((l) => ({ productoId: l.productoId || null, descripcion: l.descripcion.trim(), cantidad: Number(l.cantidad) || 0, unidad: l.unidad || null, precioUnitario: Number(l.precioUnitario) || 0 })),
    }).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false); setCab(cabeceraVacia()); setLineas([lineaVacia()]);
    toast("Pedido creado.", "ok"); cargar();
  }

  async function accion(p: Pedido, verbo: "confirmar" | "cancelar") {
    const r = await api.post<Pedido>(`/compras/pedidos/${p.id}/${verbo}`).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    toast(verbo === "confirmar" ? "Pedido confirmado." : "Pedido cancelado.", "ok");
    setDetalle(null); cargar();
  }
  function abrirFacturar(p: Pedido) {
    // El IVA lo reparte el servidor (régimen del proveedor o el de compra de cada artículo); la retención, de la ficha.
    const prov = p.proveedorId ? fichaProv.get(p.proveedorId) : undefined;
    setFacForm({
      numeroFacturaProveedor: "", fechaFactura: hoy(),
      codigoIva: "",
      porcentajeIrpf: String(prov?.porcentajeIrpfDefecto ?? 0),
    });
    setPropuesta(null); setFacturando(p); setDetalle(null);
  }
  async function facturar() {
    if (!facturando) return;
    // El error lo muestra el propio diálogo (Modal) y lo deja abierto para corregir.
    await api.post<Pedido>(`/compras/pedidos/${facturando.id}/facturar`, {
      codigoIva: facForm.codigoIva || null,
      porcentajeIrpf: Number(facForm.porcentajeIrpf) || 0,
      numeroFacturaProveedor: facForm.numeroFacturaProveedor.trim() || null,
      fechaFactura: facForm.fechaFactura || null,
    });
    const tipos = propuesta?.impuestos.length ?? 1;
    toast(tipos > 1 ? `Pedido facturado: ${tipos} gastos, uno por tipo de IVA.` : "Pedido facturado.", "ok"); setFacturando(null); cargar();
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
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (p) => <strong>{eur(p.total)}</strong> },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (p) => estadoPill(p.estado) },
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
        <div className="tarjeta-lista">
          <DataTable nombres={["pedido", "pedidos"]} exportarComo="pedidos-compra" columnas={cols} filas={pedidos} claveFila={(p) => p.id} onFila={setDetalle} vacio="No hay pedidos de compra." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nuevo pedido de compra" ancho={760} onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Crear pedido">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="pc_prov">Proveedor</label>
              <select id="pc_prov" value={cab.proveedorId} onChange={(e) => elegirProveedor(e.target.value)}>
                <option value="">Otro, sin ficha</option>
                {proveedores.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
              </select>
              {!cab.proveedorId && (
                <>
                  <label htmlFor="pc_provtxt">Nombre del proveedor</label>
                  <input id="pc_provtxt" value={cab.proveedorTexto} onChange={(e) => setCab({ ...cab, proveedorTexto: e.target.value })} />
                </>
              )}
            </div>
            <div>
              <label htmlFor="pc_fecha">Fecha</label>
              <input id="pc_fecha" type="date" value={cab.fecha} onChange={(e) => setCab({ ...cab, fecha: e.target.value })} />
              {ficha?.plazoEntregaDias != null && cab.fecha && (
                <div style={{ fontSize: 12.5, marginTop: 4 }}>Entrega prevista: {fecha(sumarDias(cab.fecha, ficha.plazoEntregaDias))} ({ficha.plazoEntregaDias} días)</div>
              )}
            </div>
            <div>
              <label htmlFor="pc_portes">Portes</label>
              <select id="pc_portes" value={cab.portes} onChange={(e) => setCab({ ...cab, portes: e.target.value as CondicionPortes })}>
                {PORTES_COMPRA.map((p) => (<option key={p.valor} value={p.valor}>{p.nombre}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="pc_incoterm">Incoterm</label>
              <select id="pc_incoterm" value={cab.incoterm} onChange={(e) => setCab({ ...cab, incoterm: e.target.value })}>
                <option value="">Sin Incoterm</option>
                {INCOTERMS.map((i) => (<option key={i.codigo} value={i.codigo}>{i.codigo} · {i.nombre}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="pc_transp">Transportista</label>
              <select id="pc_transp" value={cab.transportistaId} onChange={(e) => setCab({ ...cab, transportistaId: e.target.value })}>
                <option value="">{ficha?.transportistaHabitualId ? "El habitual del proveedor" : "Sin transportista"}</option>
                {transportistas.filter((t) => t.activo !== false || t.id === cab.transportistaId).map((t) => (<option key={t.id} value={t.id}>{t.nombre}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="pc_obs">Observaciones</label>
              <input id="pc_obs" maxLength={1000} value={cab.observaciones} onChange={(e) => setCab({ ...cab, observaciones: e.target.value })} />
            </div>
          </div>
          <div style={{ marginTop: 12, marginBottom: 6, display: "flex", justifyContent: "space-between", alignItems: "center" }}>
            <strong>Líneas</strong>
            <button className="btn small secondary" onClick={() => setLineas([...lineas, lineaVacia()])}>Añadir línea</button>
          </div>
          <LectorCodigos uso="Compra" onLeido={anadirLeido} />
          <div style={{ height: 12 }} />
          {lineas.map((l, i) => (
            <div key={i} style={{ display: "grid", gridTemplateColumns: "2fr 90px 1.3fr 1fr auto", gap: 8, marginBottom: 8, alignItems: "end" }}>
              <div>
                {i === 0 && <label htmlFor={`l_desc_${i}`}>Artículo / descripción</label>}
                <select value={l.productoId} onChange={(e) => setLinea(i, "productoId", e.target.value)} style={{ marginBottom: 4 }}>
                  <option value="">— Libre —</option>
                  {productos.filter((p) => p.seCompra !== false || p.id === l.productoId).map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
                </select>
                <input id={`l_desc_${i}`} value={l.descripcion} onChange={(e) => setLinea(i, "descripcion", e.target.value)} aria-label="Descripción" />
              </div>
              <div>
                {i === 0 && <label>Cantidad</label>}
                <input type="number" step="0.001" value={l.cantidad} onChange={(e) => setLinea(i, "cantidad", e.target.value)} aria-label={`Cantidad línea ${i + 1}`} />
              </div>
              <div>
                {i === 0 && <label>Unidad</label>}
                {prodMap.has(l.productoId) ? (
                  <select value={l.unidad} onChange={(e) => setUnidad(i, e.target.value)} aria-label={`Unidad línea ${i + 1}`}>
                    {unidadesDe(prodMap.get(l.productoId)!).map((u) => (
                      <option key={u.unidad} value={u.unidad}>{u.factor === 1 ? u.unidad : `${u.unidad} (${cantidadCon(u.factor, prodMap.get(l.productoId)?.unidad)})`}</option>
                    ))}
                  </select>
                ) : (
                  <SelectorUnidad etiqueta={`Unidad línea ${i + 1}`} valor={l.unidad} unidades={unidades} vacioTexto="Sin unidad" onCambio={(v) => setUnidad(i, v)} />
                )}
              </div>
              <div>
                {i === 0 && <label>Precio</label>}
                <input type="number" step="0.0001" value={l.precioUnitario} onChange={(e) => setLinea(i, "precioUnitario", e.target.value)} aria-label={`Precio línea ${i + 1}`} />
              </div>
              <button className="btn small ghost" onClick={() => setLineas(lineas.filter((_, j) => j !== i))} disabled={lineas.length === 1} aria-label={`Quitar línea ${i + 1}`}>✕</button>
            </div>
          ))}
          <div style={{ textAlign: "right", fontWeight: 700, marginTop: 8 }}>Total: {eur(totalNuevo)}</div>
          {ficha?.pedidoMinimo != null && totalNuevo > 0 && totalNuevo < ficha.pedidoMinimo && (
            <p role="status" style={{ color: "var(--warn)", textAlign: "right", margin: "6px 0 0" }}>
              {ficha.nombre} pide un mínimo de {eur(ficha.pedidoMinimo)} por pedido: faltan {eur(ficha.pedidoMinimo - totalNuevo)}.
            </p>
          )}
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
          {(detalle.incoterm || (detalle.portes && detalle.portes !== "NoAplica") || detalle.transportistaNombre || detalle.observaciones) && (
            <dl style={{ display: "grid", gridTemplateColumns: "auto 1fr", gap: "2px 12px", margin: "0 0 12px", fontSize: 13 }}>
              {detalle.portes && detalle.portes !== "NoAplica" && (<><dt className="muted">Portes</dt><dd style={{ margin: 0 }}>{PORTES_COMPRA.find((p) => p.valor === detalle.portes)?.nombre}</dd></>)}
              {detalle.incoterm && (<><dt className="muted">Incoterm</dt><dd style={{ margin: 0 }}>{detalle.incoterm}</dd></>)}
              {(detalle.transportistaNombre || detalle.transportistaId) && (<><dt className="muted">Transportista</dt><dd style={{ margin: 0 }}>{detalle.transportistaNombre ?? nombreTransportista(detalle.transportistaId ?? "")}</dd></>)}
              {detalle.observaciones && (<><dt className="muted">Observaciones</dt><dd style={{ margin: 0, whiteSpace: "pre-wrap" }}>{detalle.observaciones}</dd></>)}
            </dl>
          )}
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
                  <td style={{ padding: "6px 8px", textAlign: "right" }} title={l.unidad && (l.factorUnidad ?? 1) !== 1 ? `${l.unidad} de ${cantidad(l.factorUnidad ?? 1)}` : undefined}>{conUnidad(l.cantidad, l)}</td>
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
              <SelectorIva id="fac_iva" valor={facForm.codigoIva} opciones={opcionesIva} vacio="Según proveedor y artículos" onCambio={(codigoIva) => setFacForm({ ...facForm, codigoIva })} />
            </div>
            <div>
              <label htmlFor="fac_irpf">IRPF (%)</label>
              <input id="fac_irpf" type="number" value={facForm.porcentajeIrpf} onChange={(e) => setFacForm({ ...facForm, porcentajeIrpf: e.target.value })} />
            </div>
          </div>
          {errorPropuesta && <p role="alert" style={{ color: "var(--neg)", margin: "12px 0 0" }}>{errorPropuesta}</p>}
          {propuesta && (
            <table aria-label="Impuestos de la factura" style={{ width: "100%", borderCollapse: "collapse", fontSize: 13, marginTop: 16 }}>
              <thead>
                <tr style={{ textAlign: "left" }}>
                  <th style={{ padding: "6px 8px" }}>Impuesto</th>
                  <th style={{ padding: "6px 8px", textAlign: "right" }}>Base</th>
                  <th style={{ padding: "6px 8px", textAlign: "right" }}>Cuota</th>
                </tr>
              </thead>
              <tbody>
                {propuesta.impuestos.map((i) => (
                  <tr key={i.codigoIva} style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "6px 8px" }}>{etiquetaImpuesto(i)}</td>
                    <td style={{ padding: "6px 8px", textAlign: "right" }}>{eur(i.base)}</td>
                    <td style={{ padding: "6px 8px", textAlign: "right" }}>{eur(i.cuota)}</td>
                  </tr>
                ))}
                {retencion > 0 && (
                  <tr style={{ borderTop: "1px solid var(--line)" }}>
                    <td style={{ padding: "6px 8px" }} colSpan={2}>Retención IRPF ({facForm.porcentajeIrpf}%)</td>
                    <td style={{ padding: "6px 8px", textAlign: "right" }}>−{eur(retencion)}</td>
                  </tr>
                )}
                <tr style={{ borderTop: "1px solid var(--line)", fontWeight: 700 }}>
                  <td style={{ padding: "6px 8px" }} colSpan={2}>Total de la factura</td>
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{eur(propuesta.base + propuesta.cuota - retencion)}</td>
                </tr>
              </tbody>
            </table>
          )}
          {propuesta && propuesta.impuestos.length > 1 && (
            <p className="aviso" role="note">Se registrarán {propuesta.impuestos.length} gastos con este nº de factura, uno por tipo de IVA.</p>
          )}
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
                  <td style={{ padding: "6px 8px", textAlign: "right" }}>{conUnidad(l.pendienteRecibir, l)}</td>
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
