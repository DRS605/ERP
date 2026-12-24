import { useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { INCOTERMS, PORTES_COMPRA } from "../lib/comercioExterior";
import { eur, fecha } from "../lib/format";
import {
  cantidadQueSirve, comoSirve, conArticulo, conLeido, conPropuesta, conUnidad, cuerpoLinea, eurLinea, factorDeProducto, importeLinea, leerDescuento, lineaVacia, textoDescuento, unidadesDeProducto,
  usePropuestaCompra, type LineaForm, type Pedido, type ProductoCompra,
} from "../lib/pedidosCompra";
import type { CondicionPortes, Opcion, Proveedor } from "../lib/tipos";
import { cantidadCon, useUnidades, type UnidadMedida } from "../lib/unidades";
import { LectorCodigos } from "./LectorCodigos";
import { Modal } from "./Modal";
import { useCampoSerie } from "./SelectorSerie";
import { SelectorUnidad } from "./SelectorUnidad";
import { hoyIso, masDias } from "../lib/hoy";

interface CabeceraForm {
  proveedorId: string; proveedorTexto: string; fecha: string;
  incoterm: string; portes: CondicionPortes; transportistaId: string; observaciones: string;
}
interface Props {
  proveedores: Proveedor[];
  productos: ProductoCompra[];
  transportistas: Opcion[];
  onCreado: (pedido: Pedido) => void;
  onCerrar: () => void;
}

/** Alta de un pedido de compra: cada línea toma la unidad, el precio, los descuentos y la referencia del proveedor, y se pueden cambiar. */
export function NuevoPedidoCompra({ proveedores, productos, transportistas, onCreado, onCerrar }: Props) {
  const [cab, setCab] = useState<CabeceraForm>({ proveedorId: "", proveedorTexto: "", fecha: hoyIso(), incoterm: "", portes: "NoAplica", transportistaId: "", observaciones: "" });
  const [lineas, setLineas] = useState<LineaForm[]>(() => [lineaVacia()]);
  const unidades = useUnidades() ?? [];
  const deArticulo = useMemo(() => new Map(productos.map((p) => [p.id, p])), [productos]);
  const ficha = proveedores.find((p) => p.id === cab.proveedorId);
  const numeracion = useCampoSerie("pc_serie", "PedidoCompra", { terceroId: cab.proveedorId }, true);
  const total = lineas.reduce((s, l) => s + importeLinea(l), 0);
  const cambiar = (clave: string, cambio: (l: LineaForm) => LineaForm) => setLineas((prev) => prev.map((l) => (l.clave === clave ? cambio(l) : l)));

  /** Al elegir el proveedor, la cabecera toma sus condiciones de compra (se pueden cambiar en este pedido). */
  function elegirProveedor(id: string) {
    const p = proveedores.find((x) => x.id === id);
    setCab((c) => ({
      ...c,
      proveedorId: id,
      incoterm: p?.incoterm ?? "",
      portes: p?.portes ?? "NoAplica",
      transportistaId: p?.transportistaHabitualId ?? "",
      observaciones: p?.observacionesDocumentos ?? "",
    }));
  }

  // Lo que lo impide se lanza: el diálogo lo enseña y sigue abierto para corregirlo.
  async function crear() {
    const utiles = lineas.filter((l) => l.descripcion.trim() && Number(l.cantidad) > 0);
    if (utiles.length === 0) throw new Error("Añade al menos una línea con descripción y cantidad.");
    onCreado(await api.post<Pedido>("/compras/pedidos", {
      proveedorId: cab.proveedorId || null,
      proveedorTexto: cab.proveedorId ? null : cab.proveedorTexto.trim() || null,
      fecha: cab.fecha || null,
      serie: numeracion.serie,
      // Vacío viaja vacío (no null) para que no se vuelva a tomar de la ficha lo que se ha quitado aquí.
      incoterm: cab.incoterm,
      portes: cab.portes,
      transportistaId: cab.transportistaId || null,
      observaciones: cab.observaciones.trim(),
      lineas: utiles.map((l) => cuerpoLinea(l, lineas.indexOf(l) + 1)),
    }));
  }

  return (
    <Modal titulo="Nuevo pedido de compra" ancho={1080} onGuardar={crear} onCerrar={onCerrar} textoGuardar="Crear pedido">
      <div className="cabecera-pedido">
        <div>
          <label htmlFor="pc_prov">Proveedor</label>
          <select id="pc_prov" value={cab.proveedorId} onChange={(e) => elegirProveedor(e.target.value)}>
            <option value="">Otro, sin ficha</option>
            {proveedores.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
          </select>
        </div>
        {!cab.proveedorId && (
          <div>
            <label htmlFor="pc_provtxt">Nombre del proveedor</label>
            <input id="pc_provtxt" value={cab.proveedorTexto} onChange={(e) => setCab({ ...cab, proveedorTexto: e.target.value })} />
          </div>
        )}
        <div>
          <label htmlFor="pc_fecha">Fecha</label>
          <input id="pc_fecha" type="date" value={cab.fecha} onChange={(e) => setCab({ ...cab, fecha: e.target.value })} />
          {ficha?.plazoEntregaDias != null && cab.fecha && (
            <div className="dato-menor">Entrega prevista: {fecha(masDias(cab.fecha, ficha.plazoEntregaDias))} ({ficha.plazoEntregaDias} días)</div>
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
        {numeracion.campo}
        <div className="ancha">
          <label htmlFor="pc_obs">Observaciones</label>
          <input id="pc_obs" maxLength={1000} value={cab.observaciones} onChange={(e) => setCab({ ...cab, observaciones: e.target.value })} />
        </div>
      </div>

      <h3 className="seccion-ficha">Líneas</h3>
      <LectorCodigos uso="Compra" onLeido={(leido) => setLineas((prev) => conLeido(prev, leido))} />
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas" aria-label="Líneas del pedido">
          <thead>
            <tr>
              <th>Artículo o descripción</th>
              <th>Referencia del cliente</th>
              <th className="num">Cantidad</th>
              <th>Unidad</th>
              <th className="num">Precio</th>
              <th className="num">Dto. %</th>
              <th className="num">Importe</th>
              <th aria-label="Acciones" />
            </tr>
          </thead>
          {lineas.map((l, i) => (
            <Linea key={l.clave} linea={l} n={i + 1} articulo={deArticulo.get(l.productoId)} productos={productos} unidades={unidades} proveedorId={cab.proveedorId} fecha={cab.fecha}
              onCambio={(cambio) => cambiar(l.clave, cambio)} onQuitar={lineas.length > 1 ? () => setLineas(lineas.filter((x) => x.clave !== l.clave)) : undefined} />
          ))}
          <tfoot>
            <tr>
              <td colSpan={6}><button type="button" className="btn small secondary" onClick={() => setLineas([...lineas, lineaVacia()])}>+ Añadir línea</button></td>
              <td className="num"><strong aria-label="Total del pedido">{eur(total)}</strong></td>
              <td />
            </tr>
          </tfoot>
        </table>
      </div>
      {ficha?.pedidoMinimo != null && total > 0 && total < ficha.pedidoMinimo && (
        <p role="status" className="aviso">
          {ficha.nombre} pide un mínimo de {eur(ficha.pedidoMinimo)} por pedido: faltan {eur(ficha.pedidoMinimo - total)}.
        </p>
      )}
    </Modal>
  );
}

function Linea({ linea: l, n, articulo, productos, unidades, proveedorId, fecha: dia, onCambio, onQuitar }: {
  linea: LineaForm; n: number; articulo: ProductoCompra | undefined; productos: ProductoCompra[]; unidades: UnidadMedida[]; proveedorId: string; fecha: string;
  onCambio: (cambio: (l: LineaForm) => LineaForm) => void; onQuitar?: () => void;
}) {
  const pedida = Number(l.cantidad) || 0;
  usePropuestaCompra(articulo ? { productoId: articulo.id, proveedorId, cantidad: pedida, unidad: l.aMano.unidad ? l.unidad : null, fecha: dia } : null,
    (p) => onCambio((x) => conPropuesta(x, p)), () => onCambio((x) => ({ ...x, leyendo: true })));
  const poner = (campos: Partial<LineaForm>, aMano?: LineaForm["aMano"]) => onCambio((x) => ({ ...x, ...campos, aMano: { ...x.aMano, ...aMano } }));
  const malDescuento = leerDescuento(l.descuento) === null;
  return (
    <tbody>
      <tr>
        <td data-titulo="Artículo">
          <div className="articulo-linea">
            <select aria-label={`Artículo línea ${n}`} value={l.productoId} onChange={(e) => { const id = e.target.value; onCambio((x) => conArticulo(x, productos.find((p) => p.id === id))); }}>
              <option value="">Sin artículo</option>
              {productos.filter((p) => p.seCompra !== false || p.id === l.productoId).map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
            </select>
            <input aria-label={`Descripción línea ${n}`} value={l.descripcion} onChange={(e) => poner({ descripcion: e.target.value })} />
          </div>
        </td>
        <td data-titulo="Referencia del cliente"><input aria-label={`Referencia del proveedor línea ${n}`} maxLength={60} value={l.referencia} onChange={(e) => poner({ referencia: e.target.value }, { referencia: true })} /></td>
        <td data-titulo="Cantidad" className="num"><input className="num" type="number" step="any" min="0" aria-label={`Cantidad línea ${n}`} value={l.cantidad} onChange={(e) => poner({ cantidad: e.target.value })} /></td>
        <td data-titulo="Unidad">
          {articulo ? (
            <select value={l.unidad} onChange={(e) => { const u = e.target.value; onCambio((x) => conUnidad(x, u, articulo)); }} aria-label={`Unidad línea ${n}`}>
              {unidadesDeProducto(articulo).map((u) => (
                <option key={u.unidad} value={u.unidad}>{u.factor === 1 ? u.unidad : `${u.unidad} (${cantidadCon(u.factor, articulo.unidad)})`}</option>
              ))}
            </select>
          ) : (
            <SelectorUnidad etiqueta={`Unidad línea ${n}`} valor={l.unidad} unidades={unidades} vacioTexto="Sin unidad" onCambio={(u) => onCambio((x) => conUnidad(x, u, undefined))} />
          )}
        </td>
        <td data-titulo="Precio" className="num"><input className="num" type="number" step="any" min="0" aria-label={`Precio línea ${n}`} value={l.precioUnitario} onChange={(e) => poner({ precioUnitario: e.target.value }, { precio: true })} /></td>
        <td data-titulo="Dto. %" className="num">
          <input className="num" inputMode="decimal" aria-label={`Descuento línea ${n}`} aria-invalid={malDescuento || undefined} title="Un porcentaje, o dos encadenados: 40+5" value={l.descuento}
            onChange={(e) => poner({ descuento: e.target.value }, { precio: true })} />
        </td>
        <td data-titulo="Importe" className="num">{eur(importeLinea(l))}</td>
        <td className="acciones-fila">
          {onQuitar && <button type="button" className="btn small ghost" onClick={onQuitar} aria-label={`Quitar línea ${n}`}>Quitar</button>}
        </td>
      </tr>
      <Notas linea={l} articulo={articulo} conProveedor={proveedorId !== ""} onCambio={onCambio} malDescuento={malDescuento} />
    </tbody>
  );
}

/** Lo que conviene saber de la línea: de dónde sale el precio y lo que sirve el proveedor. */
function Notas({ linea: l, articulo, conProveedor, malDescuento, onCambio }: {
  linea: LineaForm; articulo: ProductoCompra | undefined; conProveedor: boolean; malDescuento: boolean; onCambio: (cambio: (l: LineaForm) => LineaForm) => void;
}) {
  const x = l.propuesta;
  const sirve = cantidadQueSirve(l, articulo);
  const [uno, dos] = leerDescuento(l.descuento) ?? [0, 0];
  const cambiado = x && l.aMano.precio && (Math.abs((Number(l.precioUnitario) || 0) - x.precio) > 0.0000005 || uno !== x.descuento || dos !== x.descuento2);
  const suPrecio = x && `${eurLinea(x.precio)}${x.descuento || x.descuento2 ? ` −${textoDescuento(x.descuento, x.descuento2)} %` : ""}`;
  const notas = [
    malDescuento && <span key="dto" className="mal">El descuento es un porcentaje, o dos con «+»: 40+5.</span>,
    x?.faltaCambio && <span key="cambio" className="mal">Precio en {x.divisa} sin tipo de cambio: se propone el de la ficha.</span>,
    x && conProveedor && x.origen === "Ficha" && !x.faltaCambio && !l.aMano.precio && <span key="ficha">Sin precio para este artículo: se propone el de la ficha.</span>,
    x && x.origen === "Proveedor" && !l.aMano.precio && (x.divisa || x.tramoDesde > 0) && (
      <span key="tramo">{[x.tramoDesde > 0 ? `Precio desde ${cantidadCon(x.tramoDesde, x.unidadPedido)}` : "Precio del proveedor", x.divisa && `convertido de ${x.divisa}`].filter(Boolean).join(", ")}.</span>
    ),
    cambiado && (
      <span key="suyo">
        {x.origen === "Proveedor" ? "Precio del proveedor" : "Precio de la ficha"}: {suPrecio}.{" "}
        <button type="button" className="enlace" onClick={() => onCambio((y) => conPropuesta({ ...y, aMano: { ...y.aMano, precio: false } }, y.propuesta))}>Usarlo</button>
      </span>
    ),
    x && sirve && (
      <span key="sirve" className="mal">
        {comoSirve(x)}.{" "}
        <button type="button" className="enlace" onClick={() => onCambio((y) => ({ ...conUnidad(y, sirve.unidad, articulo), cantidad: String(sirve.cantidad) }))}>Pedir {cantidadCon(sirve.cantidad, sirve.unidad)}</button>
      </span>
    ),
    articulo && factorDeProducto(articulo, l.unidad) !== 1 && Number(l.cantidad) > 0 && (
      <span key="base">{cantidadCon(Number(l.cantidad), l.unidad)} = {cantidadCon(Number(l.cantidad) * factorDeProducto(articulo, l.unidad), articulo.unidad)}</span>
    ),
  ].filter(Boolean);
  return notas.length === 0 ? null : (
    <tr className="notas-linea"><td colSpan={8}>{notas}</td></tr>
  );
}
