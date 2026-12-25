import { useMemo, useState, type Dispatch, type ReactNode, type SetStateAction } from "react";
import { useCargosGuardados, type CargoDeLinea, type CargoVenta } from "../lib/cargosVenta";
import { conceptoCompraNuevo, type ConceptoCompra, type ControlConceptosCompra } from "../lib/conceptosCompra";
import { cantidad, fecha } from "../lib/format";
import { etiquetaCorta, impuestosDeCompra, nombreImpuesto } from "../lib/impuestos";
import { useDinero, useMonedaEnUso } from "../lib/moneda";
import type { Almacen } from "../lib/movimientosStock";
import {
  cantidadQueSirve, comoSirve, conArticulo, conLeido, conPropuesta, conUnidad, DECIMALES_PRECIO, factorDeProducto, importeLinea, ivaDeLineaCompra, leerDescuento, lineaVacia, textoDescuento, totalesDeCompra,
  unidadesDeProducto, useArticulosDeLineas, usePropuestaCompra, type LineaEscrita, type LineaForm, type LineaPedido, type Pedido, type ProductoCompra, type ReglaIvaCompra, type TotalesPedido,
} from "../lib/pedidosCompra";
import { redondear } from "../lib/redondeo";
import { cantidadCon, useUnidades, type UnidadMedida } from "../lib/unidades";
import { ArticulosHabituales } from "./ArticulosHabituales";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { EnEuros } from "./CampoDivisa";
import { CargosDocumento, ConceptosDeLinea, FilasAparte, FilasConceptos, NotaCargos, puestosEnLinea, ResumenCargos } from "./CargosDocumento";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { LectorCodigos } from "./LectorCodigos";
import { SelectorIva } from "./SelectorIva";
import { SelectorUnidad } from "./SelectorUnidad";
import { TotalDocumento } from "./TotalDocumento";

interface Props {
  lineas: LineaForm[];
  onCambio: Dispatch<SetStateAction<LineaForm[]>>;
  proveedorId: string;
  /** El día de los precios. */
  fecha: string;
  almacenes: Almacen[];
  iva: ReglaIvaCompra;
  /** La empresa está en recargo de equivalencia: su proveedor se lo cobra. */
  conRecargo: boolean;
  /** Lo mínimo que admite el proveedor por pedido, en la moneda en la que se está haciendo. */
  minimo?: number | null;
  conceptos: ControlConceptosCompra;
}

/** Las líneas de un pedido de compra que se está haciendo o cambiando. Cada una toma la unidad, el precio, los descuentos y la referencia del proveedor, y se pueden cambiar. */
export function LineasCompra({ lineas, onCambio, proveedorId, fecha: dia, almacenes, iva, conRecargo, minimo, conceptos }: Props) {
  const moneda = useMonedaEnUso();
  const { dinero } = useDinero();
  const unidades = useUnidades() ?? [];
  const [busquedas, setBusquedas] = useState(0);
  const [ultima, setUltima] = useState("");
  const [habituales, setHabituales] = useState(false);
  const articuloDe = useArticulosDeLineas(lineas);
  const deCompra = useMemo(() => impuestosDeCompra(iva.impuestos), [iva.impuestos]);
  const codigos = lineas.map((l) => ivaDeLineaCompra(l, articuloDe(l), iva));
  const totales = conceptos.previstos?.totales ?? totalesDeCompra(lineas.map((l, i) => ({ codigoIva: codigos[i], importe: importeLinea(l) })), iva.impuestos, conRecargo);
  const guardados = useCargosGuardados(moneda, true, "/compras/conceptos/guardados");
  const nuevo = (deLinea?: string) => conceptoCompraNuevo(deLinea ? !lineas.find((l) => l.clave === deLinea)?.guardada?.conMovimiento : conceptos.enCoste, deLinea);
  const paraEscribir = { control: conceptos, compra: { nuevo }, impuestos: iva.impuestos, guardados, lineas };
  const algoRecibido = lineas.some((l) => (l.guardada?.cantidadRecibida ?? 0) > 0);

  /** Un artículo con el precio de su ficha en la moneda del pedido, hasta que llegue el del proveedor. */
  const enSuMoneda = (a: ProductoCompra): ProductoCompra => (moneda.aplicado === 1 ? a : { ...a, precioCompra: moneda.aplicado ? (a.precioCompra ?? 0) * moneda.aplicado : undefined });
  function anadir(nueva: LineaForm) {
    onCambio((antes) => [...antes, nueva]);
    // Lo siguiente es escribir cuánto, y con Intro se vuelve a buscar.
    setUltima(nueva.clave);
    setBusquedas((n) => n + 1);
  }
  const columnas = 7 + Number(algoRecibido);
  return (
    <>
      <div className="rejilla anadir-lineas">
        <Campo etiqueta="Añadir un artículo" id="lc_articulo" ancho={3}><BuscadorArticulo key={busquedas} id="lc_articulo" uso="Compra" onElegir={(a) => anadir(conArticulo(lineaVacia(), enSuMoneda(a)))} /></Campo>
        <div className="campo ancho-3"><LectorCodigos uso="Compra" onLeido={(l) => { onCambio((antes) => conLeido(antes, { ...l, producto: { ...l.producto, precioCompra: enSuMoneda(l.producto).precioCompra ?? 0 } })); }} /></div>
      </div>
      <div className="botones-lineas">
        {proveedorId && <button type="button" className="btn small secondary" onClick={() => setHabituales(true)}>Artículos habituales</button>}
        <button type="button" className="btn small terciario" onClick={() => anadir(lineaVacia())}>Línea sin artículo</button>
      </div>
      {lineas.length === 0 ? <p className="vacio-ficha">Sin líneas.</p> : (
        <>
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-lineas lineas-albaran lineas-compra" aria-label="Líneas">
              <thead>
                <tr>
                  <th>Artículo</th><th className="num">Cantidad</th>{algoRecibido && <th className="num">Recibido</th>}<th className="num">Precio</th><th className="num">Dto. %</th>
                  <th>{nombreImpuesto(codigos)}</th><th className="num">Base</th><th aria-label="Acciones" />
                </tr>
              </thead>
              {lineas.map((l, i) => (
                <Linea key={l.clave} linea={l} n={i + 1} articulo={articuloDe(l)} columnas={columnas} conRecibido={algoRecibido} nueva={l.clave === ultima} unidades={unidades} proveedorId={proveedorId} dia={dia}
                  almacenes={almacenes} codigoIva={codigos[i]} impuestos={deCompra} calculada={conceptos.linea(i)}
                  conceptos={<ConceptosDeLinea {...paraEscribir} columnas={columnas} linea={{ clave: l.clave, nombre: l.descripcion.trim() || `la línea ${i + 1}`, codigoIva: codigos[i] }} />}
                  onConcepto={() => conceptos.cambiar((antes) => [...antes, nuevo(l.clave)])}
                  onCambio={(como) => onCambio((antes) => antes.map((x) => (x.clave === l.clave ? como(x) : x)))} onQuitar={() => onCambio((antes) => antes.filter((x) => x.clave !== l.clave))} />
              ))}
            </table>
          </div>
          <CargosDocumento {...paraEscribir} />
          <TotalesCompra totales={totales} conceptos={conceptos.previstos?.cargos} neto={conceptos.previstos?.netoLineas} alDia={conceptos.alDia} />
          {!!minimo && totales.base > 0 && totales.base < minimo && <p className="aviso" role="note"><span>Pedido mínimo del proveedor: {dinero(minimo)}. Faltan {dinero(redondear(minimo - totales.base, 2))}.</span></p>}
        </>
      )}
      {habituales && (
        <ArticulosHabituales proveedorId={proveedorId} puestos={lineas.map((l) => l.productoId)} onCerrar={() => setHabituales(false)}
          onAnadir={(suyos) => {
            onCambio((antes) => [...antes, ...suyos.map((s): LineaForm => ({ ...lineaVacia(), productoId: s.productoId, descripcion: s.descripcion, cantidad: s.cantidad, unidad: s.unidad ?? "", aMano: { unidad: !!s.unidad } }))]);
            setHabituales(false);
          }} />
      )}
    </>
  );
}

function Linea({ linea: l, n, articulo, columnas, conRecibido, nueva, unidades, proveedorId, dia, almacenes, codigoIva, impuestos, calculada, conceptos, onConcepto, onCambio, onQuitar }: {
  linea: LineaForm; n: number; articulo: ProductoCompra | undefined; columnas: number; conRecibido: boolean; nueva: boolean; unidades: UnidadMedida[]; proveedorId: string; dia: string;
  almacenes: Almacen[]; codigoIva: string; impuestos: ReglaIvaCompra["impuestos"];
  /** Cómo queda con los conceptos adicionales, si el pedido lleva alguno. */
  calculada: { precioUnitario: number | null; base: number; coste: number; cargos: CargoDeLinea[] } | undefined;
  conceptos: ReactNode; onConcepto: () => void;
  onCambio: (cambio: (l: LineaForm) => LineaForm) => void; onQuitar: () => void;
}) {
  const { divisa, aplicado } = useMonedaEnUso();
  const { dinero } = useDinero();
  const [entrega, setEntrega] = useState(!!l.almacenId || !!l.fechaPrevista);
  const g = l.guardada;
  // Con algo recibido, facturado o cerrado se cambia cuánto se pide, pero ni el artículo, ni la unidad, ni el precio, ni el IVA.
  const cerrada = !!g?.conMovimiento;
  const anulada = g?.cantidadAnulada ?? 0;
  const minima = Math.max(g?.cantidadRecibida ?? 0, g?.cantidadFacturada ?? 0);
  const pedida = Number(l.cantidad) || 0;
  // El precio de una línea guardada no se pregunta hasta que cambia lo que se pide.
  const comoEstaba = g !== undefined && pedida === g.cantidad && l.unidad === (g.unidad ?? "");
  const enOtra = aplicado !== 1;
  usePropuestaCompra(!l.productoId || cerrada || comoEstaba || (enOtra && aplicado === null) ? null : {
    productoId: l.productoId, proveedorId, cantidad: pedida, unidad: l.aMano.unidad ? l.unidad : null, fecha: dia, ...(enOtra && { divisa, cambio: aplicado }),
  }, (p) => onCambio((x) => conPropuesta(x, p)), () => onCambio((x) => ({ ...x, leyendo: true })));
  const poner = (campos: Partial<LineaForm>, aMano?: LineaForm["aMano"]) => onCambio((x) => ({ ...x, ...campos, aMano: { ...x.aMano, ...aMano } }));
  const malDescuento = leerDescuento(l.descuento) === null;
  const nombre = l.descripcion.trim() || `la línea ${n}`;
  const conSuEntrega = entrega || !!l.almacenId || !!l.fechaPrevista;
  const recibida = !!g && g.cantidad - anulada <= g.cantidadRecibida;
  return (
    <tbody>
      <tr>
        <td data-titulo="Artículo">
          <div className="articulo-linea">
            <input aria-label={`Descripción de la línea ${n}`} maxLength={300} autoFocus={nueva && !l.productoId} value={l.descripcion} onChange={(e) => poner({ descripcion: e.target.value })} />
            <span className="sus-referencias">
              {articulo && <Enlace a={`/productos/${articulo.id}`} className="mono">{articulo.referencia}</Enlace>}
              <input aria-label={`Referencia del proveedor de ${nombre}`} placeholder="Ref. proveedor" maxLength={60} value={l.referencia} onChange={(e) => poner({ referencia: e.target.value }, { referencia: true })} />
              {!conSuEntrega && !recibida && <button type="button" className="enlace" aria-label={`Entrega de ${nombre}`} onClick={() => setEntrega(true)}>Entrega</button>}
            </span>
          </div>
        </td>
        <td data-titulo="Cantidad" className="num">
          <span className="cantidad-unidad">
            {anulada > 0 ? cantidad(g!.cantidad) : (
              <input className="num" type="number" step="any" min={minima} aria-label={`Cantidad de ${nombre}`} aria-invalid={pedida < minima || undefined} autoFocus={nueva && !!l.productoId} value={l.cantidad} onChange={(e) => poner({ cantidad: e.target.value })}
                onKeyDown={(e) => {
                  if (e.key !== "Enter") return;
                  e.preventDefault();
                  document.getElementById("lc_articulo")?.focus();
                }} />
            )}
            <UnidadDeLinea linea={l} nombre={nombre} articulo={articulo} fija={cerrada} unidades={unidades} onCambio={(u) => onCambio((x) => conUnidad(x, u, articulo))} />
          </span>
        </td>
        {conRecibido && <td data-titulo="Recibido" className="num">{g?.cantidadRecibida ? cantidad(g.cantidadRecibida) : ""}</td>}
        <PrecioDeLinea linea={l} nombre={nombre} fijo={cerrada} codigoIva={codigoIva} impuestos={impuestos} poner={poner} />
        <td data-titulo="Base" className="num">{dinero(calculada?.base ?? importeLinea(l))}</td>
        <td className="acciones-fila">
          <button type="button" className="btn small ghost" aria-label={`Añadir concepto a ${nombre}`} onClick={onConcepto}>+ Concepto</button>
          {!cerrada && <button type="button" className="btn small ghost" onClick={onQuitar} aria-label={`Quitar ${nombre}`}>Quitar</button>}
        </td>
      </tr>
      {conSuEntrega && (
        <tr className="notas-linea">
          <td colSpan={columnas}>
            <div className="mas-de-linea">
              {almacenes.length > 1 && (
                <label>Almacén
                  <select aria-label={`Almacén de ${nombre}`} value={l.almacenId ?? ""} onChange={(e) => poner({ almacenId: e.target.value })}>
                    <option value="">Según pedido</option>
                    {l.almacenId && !almacenes.some((a) => a.id === l.almacenId) && <option value={l.almacenId}>{g?.almacenNombre ?? "Almacén"}</option>}
                    {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
                  </select>
                </label>
              )}
              <label>Entrega <input type="date" aria-label={`Fecha de entrega de ${nombre}`} min={dia} value={l.fechaPrevista ?? ""} onChange={(e) => poner({ fechaPrevista: e.target.value })} /></label>
              <button type="button" className="btn small ghost" aria-label={`Quitar la entrega de ${nombre}`} onClick={() => { setEntrega(false); poner({ almacenId: "", fechaPrevista: "" }); }}>Según pedido</button>
            </div>
          </td>
        </tr>
      )}
      <Notas linea={l} articulo={articulo} columnas={columnas} conProveedor={proveedorId !== ""} cerrada={cerrada} malDescuento={malDescuento} menosDeLoRecibido={pedida < minima ? minima : 0} onCambio={onCambio}>
        {!!calculada?.cargos.length && <NotaCargos precio={calculada.precioUnitario} cargos={calculada.cargos} costeDeEntrada={calculada.coste} />}
      </Notas>
      {conceptos}
    </tbody>
  );
}

/** En qué unidad va una línea: las del artículo o, sin él, cualquiera. */
export function UnidadDeLinea({ linea: l, nombre, articulo, fija, unidades, onCambio }: { linea: LineaEscrita; nombre: string; articulo: ProductoCompra | undefined; fija: boolean; unidades: UnidadMedida[]; onCambio: (unidad: string) => void }) {
  if (fija || (!articulo && l.productoId)) return l.unidad ? <span>{l.unidad}</span> : null;
  if (!articulo) return <SelectorUnidad etiqueta={`Unidad de ${nombre}`} valor={l.unidad} unidades={unidades} vacioTexto="Sin unidad" onCambio={onCambio} />;
  const suyas = unidadesDeProducto(articulo);
  return (
    <select value={l.unidad} onChange={(e) => onCambio(e.target.value)} aria-label={`Unidad de ${nombre}`}>
      {!suyas.some((u) => u.unidad === l.unidad) && <option value={l.unidad}>{l.unidad}</option>}
      {suyas.map((u) => <option key={u.unidad} value={u.unidad}>{u.factor === 1 ? u.unidad : `${u.unidad} (${cantidadCon(u.factor, articulo.unidad)})`}</option>)}
    </select>
  );
}

/** El precio, los descuentos y el impuesto de una línea: tres celdas. */
export function PrecioDeLinea({ linea: l, nombre, fijo, codigoIva, impuestos, poner, sinImpuesto }: {
  linea: LineaEscrita; nombre: string; fijo: boolean; codigoIva: string; impuestos: ReglaIvaCompra["impuestos"]; poner: (campos: Partial<LineaEscrita>, aMano?: LineaEscrita["aMano"]) => void;
  /** No lleva ninguno: qué es. */
  sinImpuesto?: string;
}) {
  const { unitario } = useDinero();
  return fijo ? (
    <>
      <td data-titulo="Precio" className="num">{unitario(Number(l.precioUnitario) || 0, DECIMALES_PRECIO)}</td>
      <td data-titulo="Dto. %" className="num">{l.descuento}</td>
      <td data-titulo="Impuesto">{etiquetaCorta(impuestos.find((x) => x.codigo === codigoIva) ?? { codigo: codigoIva, porcentaje: 0 })}</td>
    </>
  ) : (
    <>
      <td data-titulo="Precio" className="num"><input className="num precio" type="number" step="any" min="0" aria-label={`Precio de ${nombre}`} value={l.precioUnitario} onChange={(e) => poner({ precioUnitario: e.target.value }, { precio: true })} /></td>
      <td data-titulo="Dto. %" className="num">
        <input className="num corto" inputMode="decimal" aria-label={`Descuento de ${nombre}`} aria-invalid={leerDescuento(l.descuento) === null || undefined} title="Un porcentaje, o dos encadenados: 40+5" value={l.descuento} onChange={(e) => poner({ descuento: e.target.value }, { precio: true })} />
      </td>
      <td data-titulo="Impuesto">{sinImpuesto ?? <SelectorIva corto valor={codigoIva} opciones={impuestos} nombre={`Impuesto de ${nombre}`} onCambio={(elegido) => poner({ codigoIva: elegido })} />}</td>
    </>
  );
}

/** De dónde sale el precio que se propone para una línea y, si se ha puesto otro, cuál era. */
export function useNotasDePrecio<L extends LineaEscrita>(l: L, conProveedor: boolean, onCambio: (cambio: (l: L) => L) => void): ReactNode[] {
  const { unitario } = useDinero();
  const x = l.propuesta;
  if (!x) return [];
  const [uno, dos] = leerDescuento(l.descuento) ?? [0, 0];
  const cambiado = l.aMano.precio && (Math.abs((Number(l.precioUnitario) || 0) - x.precio) > 0.0000005 || uno !== x.descuento || dos !== x.descuento2);
  const suPrecio = `${unitario(x.precio, DECIMALES_PRECIO)}${x.descuento || x.descuento2 ? ` −${textoDescuento(x.descuento, x.descuento2)} %` : ""}`;
  return [
    x.faltaCambio && <span key="cambio" className="mal">Precio del proveedor en {x.divisa} sin tipo de cambio. Precio según ficha del artículo.</span>,
    conProveedor && x.origen === "Ficha" && !x.faltaCambio && !l.aMano.precio && <span key="ficha">Precio según ficha del artículo.</span>,
    x.origen === "Proveedor" && !l.aMano.precio && (x.divisa || x.tramoDesde > 0) && (
      <span key="tramo">{[x.tramoDesde > 0 ? `Precio desde ${cantidadCon(x.tramoDesde, x.unidadPedido)}` : "Precio del proveedor", x.divisa && `convertido de ${x.divisa}`].filter(Boolean).join(", ")}.</span>
    ),
    cambiado && (
      <span key="suyo">
        {x.origen === "Proveedor" ? "Precio del proveedor" : "Precio de la ficha"}: {suPrecio}.{" "}
        <button type="button" className="enlace" onClick={() => onCambio((y) => conPropuesta({ ...y, aMano: { ...y.aMano, precio: false } }, y.propuesta))}>Usarlo</button>
      </span>
    ),
  ].filter(Boolean);
}
export const MalDescuento = () => <span className="mal">El descuento es un porcentaje, o dos con «+»: 40+5.</span>;

/** De dónde sale el precio de la línea, cómo la sirve el proveedor y lo que ya no se espera de ella. */
function Notas({ linea: l, articulo, columnas, conProveedor, cerrada, malDescuento, menosDeLoRecibido, onCambio, children }: {
  linea: LineaForm; articulo: ProductoCompra | undefined; columnas: number; conProveedor: boolean; cerrada: boolean; malDescuento: boolean; menosDeLoRecibido: number; onCambio: (cambio: (l: LineaForm) => LineaForm) => void;
  children?: ReactNode;
}) {
  const dePrecio = useNotasDePrecio(l, conProveedor, onCambio);
  const x = cerrada ? null : l.propuesta;
  const sirve = x && cantidadQueSirve(l, articulo);
  const factor = l.guardada && !l.articulo && l.unidad === l.guardada.unidad ? l.guardada.factorUnidad ?? 1 : factorDeProducto(articulo, l.unidad);
  const notas = [
    menosDeLoRecibido > 0 && <span key="minimo" className="mal">Recibido o facturado: {cantidadCon(menosDeLoRecibido, l.unidad)}. Es la cantidad mínima.</span>,
    !!l.guardada?.cantidadAnulada && <span key="anulada">Pendiente cerrado: {cantidadCon(l.guardada.cantidadAnulada, l.unidad)}{l.guardada.motivoAnulada && `: ${l.guardada.motivoAnulada}`}.</span>,
    malDescuento && <MalDescuento key="dto" />,
    ...(cerrada ? [] : dePrecio),
    x && sirve && (
      <span key="sirve" className="mal">
        {comoSirve(x)}.{" "}
        <button type="button" className="enlace" onClick={() => onCambio((y) => ({ ...conUnidad(y, sirve.unidad, articulo), cantidad: String(sirve.cantidad) }))}>Pedir {cantidadCon(sirve.cantidad, sirve.unidad)}</button>
      </span>
    ),
    articulo && factor !== 1 && Number(l.cantidad) > 0 && <span key="base">{cantidadCon(Number(l.cantidad), l.unidad)} = {cantidadCon(redondear(Number(l.cantidad) * factor, 3), articulo.unidad)}</span>,
  ].filter(Boolean);
  return notas.length === 0 && !children ? null : <tr className="notas-linea"><td colSpan={columnas}>{notas}{children}</td></tr>;
}

/** Las líneas y los totales de un pedido que no se está cambiando. */
export function CompraLeida({ pedido: p }: { pedido: Pedido }) {
  return (
    <>
      <LineasCompraLeidas lineas={p.lineas} conceptos={p.conceptos} totales={p.totales} />
      <ResumenCargos cargos={p.conceptos} compra />
      <TotalesCompra totales={p.totales} conceptos={p.conceptos} neto={p.netoLineas} />
    </>
  );
}

/** Las líneas de un pedido, con lo recibido y lo facturado de cada una. */
export function LineasCompraLeidas({ lineas, conceptos, totales }: { lineas: LineaPedido[]; conceptos?: ConceptoCompra[] | null; totales?: TotalesPedido | null }) {
  const { dinero, unitario } = useDinero();
  const tipoDe = (codigo: string | null | undefined) => {
    if (!codigo) return "";
    const d = totales?.desglose.find((x) => x.codigoIva === codigo);
    return d ? etiquetaCorta(d.porcentaje || !/^IVA/i.test(codigo) ? { codigo, porcentaje: d.porcentaje } : { codigo, nombre: d.nombre, porcentaje: 0 }) : codigo;
  };
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Líneas">
        <thead>
          <tr>
            <th>Artículo</th><th className="num">Cantidad</th><th className="num">Recibido</th><th className="num">Facturado</th><th className="num">Precio</th><th className="num">Dto. %</th><th>{nombreImpuesto(lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th>
          </tr>
        </thead>
        {lineas.map((l) => (
          <tbody key={l.id}>
            <tr>
              <td data-titulo="Artículo">
                <div>
                  {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
                  {l.referenciaProveedor && <span className="dato-menor">Ref. proveedor <span className="mono">{l.referenciaProveedor}</span></span>}
                  {(l.almacenNombre || l.fechaPrevista) && <span className="dato-menor">{[l.almacenNombre, l.fechaPrevista && `entrega el ${fecha(l.fechaPrevista)}`].filter(Boolean).join(" · ")}</span>}
                  {!!l.cantidadAnulada && <span className="dato-menor">Pendiente cerrado: {cantidadCon(l.cantidadAnulada, l.unidad)}{l.motivoAnulada && `: ${l.motivoAnulada}`}</span>}
                  {!!l.conceptos?.length && <NotaCargos cargos={l.conceptos} costeDeEntrada={l.costeUnitario} />}
                </div>
              </td>
              <td data-titulo="Cantidad" className="num" title={l.unidad && (l.factorUnidad ?? 1) !== 1 ? `${l.unidad} de ${cantidad(l.factorUnidad ?? 1)}` : undefined}>{cantidadCon(l.cantidad, l.unidad)}</td>
              <td data-titulo="Recibido" className="num">{l.cantidadRecibida ? cantidad(l.cantidadRecibida) : ""}</td>
              <td data-titulo="Facturado" className="num">{l.cantidadFacturada ? cantidad(l.cantidadFacturada) : ""}</td>
              <td data-titulo="Precio" className="num">{unitario(l.precioUnitario, DECIMALES_PRECIO)}</td>
              <td data-titulo="Dto. %" className="num">{textoDescuento(l.descuento, l.descuento2)}</td>
              <td data-titulo="Impuesto">{tipoDe(l.codigoIva)}</td>
              <td data-titulo="Base" className="num">{dinero(l.importe)}</td>
            </tr>
            <FilasConceptos columnas={8} conceptos={puestosEnLinea(conceptos, l.id, tipoDe, true)} />
          </tbody>
        ))}
      </table>
    </div>
  );
}

/** Lo que suma un pedido de compra, con los conceptos adicionales que van aparte y sus impuestos por tipos. @param neto Lo que suman las líneas, sin ellos. */
export function TotalesCompra({ totales: t, enEuros, conceptos, neto = 0, alDia = true }: { totales: TotalesPedido | null | undefined; enEuros?: number; conceptos?: CargoVenta[] | null; neto?: number; alDia?: boolean }) {
  const { dinero } = useDinero();
  return !t ? null : (
    <>
      <div className={`totales-documento${alDia ? "" : " calculando"}`}>
        <FilasAparte cargos={conceptos} neto={neto} />
        <TotalDocumento etiqueta="Base imponible" valor={dinero(t.base)} />
        {t.desglose.filter((d) => d.base !== 0 || t.desglose.length === 1).map((d) => (
          <TotalDocumento key={d.codigoIva} etiqueta={`${nombreImpuesto([d.codigoIva])} ${cantidad(d.porcentaje)} %${t.desglose.length > 1 ? ` de ${dinero(d.base)}` : ""}`} valor={dinero(d.cuota)} />
        ))}
        {t.recargo !== 0 && <TotalDocumento etiqueta="Recargo de equivalencia" valor={dinero(t.recargo)} />}
        <TotalDocumento etiqueta="Total" valor={dinero(t.total)} fuerte />
      </div>
      <EnEuros total={t.total} enEuros={enEuros} />
    </>
  );
}
