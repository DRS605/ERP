import { useCallback, useEffect, useMemo, useState } from "react";
import { almacenesDeEntrada, leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import type { Almacen } from "../lib/movimientosStock";
import { useToast } from "../lib/toast";
import { eur, fecha, cantidad } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { NuevoPedidoCompra } from "../components/NuevoPedidoCompra";
import { AlbaranesDePedido } from "../components/AlbaranesDePedido";
import { RecibirPedidoCompra } from "../components/RecibirPedidoCompra";
import { EtiquetasArticulos } from "../components/EtiquetasArticulos";
import type { EtiquetaPedida } from "../lib/etiquetas";
import { PORTES_COMPRA } from "../lib/comercioExterior";
import { etiquetaImpuesto, impuestosDeCompra, useImpuestos } from "../lib/impuestos";
import { SelectorIva } from "../components/SelectorIva";
import { ivasDeCompra, type TipoIvaEmpresa } from "../lib/regimenIva";
import { eurLinea, textoDescuento, type LineaPedido, type Pedido, type ProductoCompra } from "../lib/pedidosCompra";
import type { Opcion, Proveedor } from "../lib/tipos";
import { cantidadCon } from "../lib/unidades";
import { hoyIso } from "../lib/hoy";

/** Lo que se registraría al facturar ahora el pedido (GET /compras/pedidos/{id}/propuesta-factura). */
interface PropuestaFactura {
  porcentajeIrpf: number; base: number; cuota: number;
  impuestos: { codigoIva: string; nombre: string; porcentaje: number; base: number; cuota: number }[];
}
interface FacturaForm { numeroFacturaProveedor: string; fechaFactura: string; codigoIva: string; porcentajeIrpf: string; }

/** Cantidad con su unidad; una línea antigua o libre puede no llevarla. */
const conUnidad = (n: number, l: LineaPedido) => cantidadCon(n, l.unidad);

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
  const [productos, setProductos] = useState<ProductoCompra[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [error, setError] = useState("");

  const [nuevo, setNuevo] = useState(false);
  const [transportistas, setTransportistas] = useState<Opcion[]>([]);
  const [tiposIva, setTiposIva] = useState<TipoIvaEmpresa[]>([]);

  const [detalle, setDetalle] = useState<Pedido | null>(null);
  const [recibir, setRecibir] = useState<Pedido | null>(null);
  const [etiquetar, setEtiquetar] = useState<EtiquetaPedida[]>([]);
  const [facturando, setFacturando] = useState<Pedido | null>(null);
  const [facForm, setFacForm] = useState<FacturaForm>({ numeroFacturaProveedor: "", fechaFactura: hoyIso(), codigoIva: "", porcentajeIrpf: "0" });
  const [propuesta, setPropuesta] = useState<PropuestaFactura | null>(null);
  const [errorPropuesta, setErrorPropuesta] = useState("");
  const { impuestos } = useImpuestos(facturando !== null);

  const cargar = useCallback(() => {
    api.get<Pedido[]>("/compras/pedidos").then(setPedidos).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(() => {
    cargar();
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
    api.get<ProductoCompra[]>("/productos").then(setProductos).catch(() => setProductos([]));
    void leerAlmacenes().then((l) => setAlmacenes(almacenesDeEntrada(l)));
    api.get<TipoIvaEmpresa[]>("/tipos-iva").then((t) => setTiposIva(Array.isArray(t) ? t : [])).catch(() => setTiposIva([]));
    api.get<Opcion[]>("/transportistas").then((t) => setTransportistas(Array.isArray(t) ? t : [])).catch(() => setTransportistas([]));
  }, [cargar]);

  const nombreProv = useMemo(() => new Map(proveedores.map((p) => [p.id, p.nombre])), [proveedores]);
  const fichaProv = useMemo(() => new Map(proveedores.map((p) => [p.id, p])), [proveedores]);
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

  const quienEs = (p: Pedido) => p.proveedorTexto || (p.proveedorId ? nombreProv.get(p.proveedorId) ?? "Proveedor" : "—");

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
      numeroFacturaProveedor: "", fechaFactura: hoyIso(),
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

  const conDescuentos = detalle?.lineas.some((l) => l.descuento || l.descuento2);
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
        <NuevoPedidoCompra proveedores={proveedores} productos={productos} transportistas={transportistas} onCerrar={() => setNuevo(false)}
          onCreado={(p) => { setNuevo(false); toast(p?.numeroCompleto ? `Pedido ${p.numeroCompleto} creado.` : "Pedido creado.", "ok"); cargar(); }} />
      )}

      {detalle && (
        <Modal titulo={`Pedido ${detalle.numeroCompleto}`} ancho={860} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span>{estadoPill(detalle.estado)} <span className="muted">· {quienEs(detalle)} · {fecha(detalle.fecha)}</span></span>
            <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
              {detalle.estado === "Borrador" && <button className="btn small" onClick={() => accion(detalle, "confirmar")}>Confirmar</button>}
              {(detalle.estado === "Confirmado" || detalle.estado === "Recibido" || detalle.estado === "Facturado") && !detalle.recibidoCompleto && <button className="btn small" onClick={() => { setRecibir(detalle); setDetalle(null); }}>Recibir</button>}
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
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-lineas" aria-label="Líneas del pedido">
              <thead>
                <tr>
                  <th>Descripción</th>
                  <th className="num">Cantidad</th>
                  <th className="num">Recibido</th>
                  <th className="num">Facturado</th>
                  <th className="num">Precio</th>
                  {conDescuentos && <th className="num">Dto. %</th>}
                  <th className="num">Importe</th>
                </tr>
              </thead>
              <tbody>
                {detalle.lineas.map((l) => (
                  <tr key={l.id}>
                    <td data-titulo="Descripción"><div>{l.descripcion}{l.referenciaProveedor && <span className="dato-menor">Su ref. <span className="mono">{l.referenciaProveedor}</span></span>}</div></td>
                    <td data-titulo="Cantidad" className="num" title={l.unidad && (l.factorUnidad ?? 1) !== 1 ? `${l.unidad} de ${cantidad(l.factorUnidad ?? 1)}` : undefined}>{conUnidad(l.cantidad, l)}</td>
                    <td data-titulo="Recibido" className="num">{cantidad(l.cantidadRecibida)}</td>
                    <td data-titulo="Facturado" className="num">{cantidad(l.cantidadFacturada)}</td>
                    <td data-titulo="Precio" className="num">{eurLinea(l.precioUnitario)}</td>
                    {conDescuentos && <td data-titulo="Dto. %" className="num">{textoDescuento(l.descuento, l.descuento2)}</td>}
                    <td data-titulo="Importe" className="num">{eur(l.importe)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div style={{ textAlign: "right", fontWeight: 700, marginTop: 10 }}>Total: {eur(detalle.total)}</div>
          {conRecepciones(detalle) && <AlbaranesDePedido pedidoId={detalle.id} />}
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

      {etiquetar.length > 0 && <EtiquetasArticulos ids={[...new Set(etiquetar.map((e) => e.productoId))]} pedidas={etiquetar} onCerrar={() => setEtiquetar([])} />}
      {recibir && (
        <RecibirPedidoCompra pedido={recibir} almacenes={almacenes} onCerrar={() => setRecibir(null)} onRecibido={(avisos, etiquetas) => { setRecibir(null); setEtiquetar(etiquetas); if (avisos.length) toast(avisos.join(" "), "err"); else toast("Mercancía recibida.", "ok"); cargar(); }} />
      )}
    </div>
  );
}
