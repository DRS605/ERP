import { useMemo, useRef, useState, type Dispatch, type ReactNode, type SetStateAction } from "react";
import type { LineaAlbaran } from "../lib/albaranesVenta";
import type { Articulo } from "../lib/articulos";
import { vanAparte, type CargoVenta, type ControlCargos } from "../lib/cargosVenta";
import { llevaMarcas } from "../lib/facturasPeriodicas";
import { cantidad } from "../lib/format";
import { etiquetaCorta, impuestosDeVenta, ivaGeneral, nombreImpuesto, type Impuesto } from "../lib/impuestos";
import {
  baseDeLinea, conLeida, describirLoteParaServir, existenciasPara, ivaDeLinea, libresPara, lineaDeArticulo, lineaLibre, lotesParaServir, partida, precioConLosSuyos, seCobran, yaSalido, type LineaEnAlbaran,
} from "../lib/lineasAlbaran";
import { useDinero, useMonedaEnUso } from "../lib/moneda";
import type { DisponibilidadArticulo } from "../lib/movimientosStock";
import type { LineaPedido } from "../lib/pedidosVenta";
import { usePorId } from "../lib/porId";
import { conElSuyo, usePreciosVenta } from "../lib/preciosVenta";
import type { IvaRegimen } from "../lib/regimenIva";
import { cantidadCon, unidadPara } from "../lib/unidades";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { CargosDocumento, EnLaFactura, NotaCargos, ResumenCargos, TotalesEscritos } from "./CargosDocumento";
import { redondear } from "../lib/redondeo";
import { NotaPrecio } from "./NotaPrecio";
import { codigoIvaEfectivo, totalesLineas, type ProductoOpcion } from "../lib/totalesVenta";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { LectorCodigos } from "./LectorCodigos";
import { SelectorIva } from "./SelectorIva";

/** Un albarán dice de qué lote sale y si lo hay en el almacén; una factura, si lo hay para lo que no se entregó antes; un pedido, cuánto ha salido ya y si queda libre. En un presupuesto las existencias aún no cuentan. */
const TEXTOS = {
  albaran: { vacio: "Todavía no hay nada que entregar.", tabla: "Lo que se entrega" },
  pedido: { vacio: "Todavía no se ha pedido nada.", tabla: "Lo que se pide" },
  presupuesto: { vacio: "Todavía no se ofrece nada.", tabla: "Lo que se ofrece" },
  factura: { vacio: "Todavía no se factura nada.", tabla: "Lo que se factura" },
  periodica: { vacio: "Todavía no se factura nada.", tabla: "Lo que se factura cada vez" },
};
/** Qué le falta a la línea del documento del que se recupera. */
const LE_FALTAN = { "Albarán": "por facturar", Pedido: "por entregar", Presupuesto: "por entregar" };

interface Props {
  documento?: keyof typeof TEXTOS;
  lineas: LineaEnAlbaran[];
  onCambio: Dispatch<SetStateAction<LineaEnAlbaran[]>>;
  clienteId: string;
  /** Quién lo paga, como se manda. */
  facturarAId?: string;
  /** El día de los precios. */
  fecha: string;
  /** De dónde sale; vacío: de donde lo haya. */
  almacenId: string;
  impuestos: Impuesto[];
  ivaRegimen: IvaRegimen | null;
  /** Quien lo paga está en recargo de equivalencia. */
  conRecargo: boolean;
  /** Las líneas con las que se guardó el albarán, y si sigue saliendo del mismo almacén: lo que se llevaron se puede volver a servir. */
  guardadas?: LineaAlbaran[];
  mismoAlmacen?: boolean;
  /** Las líneas con las que se guardó el pedido: lo que ha salido, lo que tienen reservado y lo que ya no se entrega. */
  pedidas?: LineaPedido[];
  /** Lo entregado ya no se toca (va en una carta de porte): solo los precios. */
  soloPrecios?: boolean;
  /** Sus cargos y abonos. */
  cargos: ControlCargos;
  /** Los que tiene, si ya no se pueden cambiar porque hay algo facturado. */
  cargosCerrados?: CargoVenta[];
  /** Abre lo que se puede traer de pedidos y presupuestos. */
  onRecuperar?: () => void;
  textoRecuperar?: string;
  /** De una factura periódica: lo que se puede poner en las descripciones y cómo sale el texto de cada línea en la próxima. */
  periodica?: { marcas: { marca: string; nombre: string }[]; textos: (string | undefined)[] };
  /** Sus totales, si no son los de las líneas con sus cargos. */
  pie?: ReactNode;
}

/** Las líneas de un documento de venta que se está haciendo o cambiando: qué artículos, cuántos, a qué precio y si los hay en el almacén. */
export function LineasVenta({ documento = "albaran", lineas, onCambio, clienteId, facturarAId, fecha, almacenId, impuestos, ivaRegimen, conRecargo, guardadas, mismoAlmacen = true, pedidas, soloPrecios, cargos, cargosCerrados, onRecuperar, textoRecuperar = "Recuperar de pedidos y presupuestos", periodica, pie }: Props) {
  const moneda = useMonedaEnUso();
  const { dinero, unitario } = useDinero();
  usePreciosVenta(lineas, onCambio, clienteId, fecha, facturarAId, moneda);
  const [esPedido, esAlbaran, esFactura, esPeriodica] = [documento === "pedido", documento === "albaran", documento === "factura", documento === "periodica"];
  // Lo que se factura de un albarán ya salió del almacén.
  const porSalir = useMemo(() => lineas.filter((l) => l.origen?.tipo !== "Albarán"), [lineas]);
  const textos = TEXTOS[documento];
  const [busquedas, setBusquedas] = useState(0);
  const [ultima, setUltima] = useState("");
  /** La descripción en la que se ha escrito por última vez: ahí van las marcas. */
  const descrita = useRef<{ clave: string; campo: HTMLInputElement } | null>(null);
  const ids = lineas.map((l) => l.productoId);
  const articulos = usePorId<Articulo>(ids, (id) => `/productos/${id}`);
  const conStock = (id: string) => articulos.get(id)?.controlarStock === true && !articulos.get(id)?.esCompuesto;
  const hay = usePorId<DisponibilidadArticulo>(soloPrecios || documento === "presupuesto" || esPeriodica ? [] : porSalir.map((l) => l.productoId).filter(conStock), (id) => `/inventario/disponibilidad/${id}`);
  const salido = useMemo(() => (mismoAlmacen ? yaSalido(guardadas ?? []) : []), [guardadas, mismoAlmacen]);
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  const totales = totalesLineas(lineas.map((l) => ({ ...l, cantidad: seCobran(l), precioUnitario: precioConLosSuyos(l) ?? 0 })), impuestos, ivaRegimen, conRecargo ? ([...articulos.values()].filter(Boolean) as ProductoOpcion[]) : undefined, true);

  /** Un artículo con el precio de su ficha en la moneda del documento, hasta que llegue el del cliente. */
  const enSuMoneda = (a: Articulo): Articulo => (moneda.aplicado === 1 ? a : { ...a, precioUnitario: redondear(a.precioUnitario * (moneda.aplicado ?? 1), 4) });
  const cambiar = (clave: string, cambio: Partial<LineaEnAlbaran>) => onCambio((antes) => antes.map((l) => (l.clave === clave ? { ...l, ...cambio } : l)));
  function anadir(nueva: LineaEnAlbaran) {
    onCambio((antes) => [...antes, nueva]);
    // Lo siguiente es escribir cuánto, y con Intro se vuelve a buscar.
    setUltima(nueva.clave);
    setBusquedas((n) => n + 1);
  }
  function ponerMarca(marca: string) {
    const suya = lineas.find((l) => l.clave === descrita.current?.clave);
    const l = suya ?? lineas[lineas.length - 1];
    const donde = suya ? descrita.current!.campo.selectionStart ?? l.descripcion.length : l.descripcion.length;
    const antes = l.descripcion.slice(0, donde);
    cambiar(l.clave, { descripcion: `${antes}${antes && !/[\s(«]$/.test(antes) ? " " : ""}${marca}${l.descripcion.slice(donde)}`.slice(0, 300) });
  }
  const conLotes = (l: LineaEnAlbaran) => esAlbaran && !l.esKit && !!l.productoId && (!!l.lote || (conStock(l.productoId) && articulos.get(l.productoId)?.seguimiento !== "Ninguno"));
  const hayLotes = lineas.some(conLotes);
  const algoServido = !!pedidas?.some((l) => l.cantidadServida > 0);
  const columnas = 7 + Number(hayLotes) + Number(algoServido);

  return (
    <>
      {!soloPrecios && (
        <>
          <div className="rejilla anadir-lineas">
            <Campo etiqueta="Añadir un artículo" id="av_articulo" ancho={3}><BuscadorArticulo key={busquedas} id="av_articulo" uso="Venta" clienteId={clienteId} onElegir={(a) => anadir(lineaDeArticulo(enSuMoneda(a)))} /></Campo>
            <div className="campo ancho-3"><LectorCodigos uso="Venta" clienteId={clienteId} onLeido={(l) => { onCambio((antes) => conLeida(antes, { ...l, producto: enSuMoneda(l.producto) })); }} /></div>
          </div>
          <div className="botones-lineas">
            {onRecuperar && <button type="button" className="btn small secondary" onClick={onRecuperar}>{textoRecuperar}</button>}
            <button type="button" className="btn small terciario" onClick={() => anadir(lineaLibre(ivaGeneral(impuestos)))}>Línea sin artículo</button>
          </div>
        </>
      )}
      {lineas.length === 0 ? <p className="vacio-ficha">{textos.vacio}</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas lineas-albaran" aria-label={textos.tabla}>
            <thead>
              <tr>
                <th>Artículo</th>{hayLotes && <th>Lote</th>}<th className="num">Cantidad</th>{algoServido && <th className="num">Servido</th>}<th className="num">Precio</th><th className="num">Dto. %</th>
                <th>{nombreImpuesto(lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th><th aria-label="Acciones" />
              </tr>
            </thead>
            {lineas.map((l, i) => {
              const articulo = articulos.get(l.productoId);
              const guardada = l.id ? guardadas?.find((g) => g.id === l.id) : undefined;
              const cerrada = l.facturada > 0;
              // Un pedido del que ya ha salido algo: se cambia cuánto se pide, pero ni el artículo, ni el precio, ni el IVA.
              const pedida = l.id ? pedidas?.find((g) => g.id === l.id) : undefined;
              const entregada = l.origen?.tipo === "Albarán";
              const precioCerrado = cerrada || !!l.movida || entregada;
              const anulada = l.anulada ?? 0;
              const fijo = l.tarifa?.permiteCambiar === false || !!l.segunTarifa;
              const iva = ivaDeLinea(l, impuestos, ivaRegimen);
              const calculada = cargos.linea(i);
              const base = l.precioUnitario === null ? null : calculada?.base ?? baseDeLinea(l);
              // Lo que le suman: lo que se acaba de repartir o, con algo facturado, lo que ya llevaba.
              const suyos = cargosCerrados ? guardada?.cargos?.filter((c) => !c.heredado) : calculada?.cargos;
              const llevaLotes = conLotes(l);
              const lotes = llevaLotes ? lotesParaServir(l.productoId, hay.get(l.productoId), almacenId, salido) : [];
              const elegido = lotes.find((x) => x.lote === l.lote);
              const seMira = !soloPrecios && !cerrada && !entregada && conStock(l.productoId) && !!hay.get(l.productoId);
              const stock = seMira && (esAlbaran || esFactura) ? existenciasPara(l, porSalir, hay.get(l.productoId), almacenId, salido) : null;
              const falta = stock !== null && stock.piden > stock.hay;
              const libres = seMira && esPedido ? libresPara(l.productoId, lineas, hay.get(l.productoId), almacenId, pedidas) : null;
              const menosDeLoServido = Number(l.cantidad) < (l.minima ?? 0);
              const deMas = l.origen?.pendiente !== undefined && Number(l.cantidad) > l.origen.pendiente;
              // De un presupuesto se puede pedir más de lo que se ofreció, al mismo precio; entregar más de lo que falta, no.
              const seExcede = deMas && !esPedido;
              const n = i + 1;
              const nombre = l.descripcion || `la línea ${n}`;
              const puedeCantidad = !soloPrecios && !cerrada && anulada === 0;
              const escribirPrecio = (valor: string) => cambiar(l.clave, { precioUnitario: valor.trim() === "" ? null : Number(valor), aMano: true });
              const notas = [
                l.origen && (
                  <span key="origen" className={seExcede ? "mal" : undefined}>
                    Del {l.origen.tipo.toLowerCase()} <span className="mono">{l.origen.numero}</span>{l.origen.pedido && <>, pedido <span className="mono">{l.origen.pedido}</span></>}{esFactura && l.origen.recibe && ` de ${l.origen.recibe}`}
                    {deMas && (seExcede ? `, al que solo le faltan ${cantidadCon(l.origen.pendiente!, articulo?.unidad)}${esFactura ? ` ${LE_FALTAN[l.origen.tipo]}` : ""}` : `, donde quedaban ${cantidadCon(l.origen.pendiente!, articulo?.unidad)}: el resto va al mismo precio`)}
                  </span>
                ),
                falta && (
                  <span key="stock" className="mal">
                    {l.lote ? `Del lote ${l.lote} ${stock.hay > 0 ? `solo hay ${cantidadCon(stock.hay, articulo?.unidad)}` : "no queda nada"}.`
                      : stock.hay > 0 ? `Solo hay ${cantidadCon(stock.hay, articulo?.unidad)}: lo demás saldrá sin existencias.` : "No hay existencias: saldrá en negativo."}
                  </span>
                ),
                libres && libres.faltan > 0 && (
                  <span key="libres" className="mal">{libres.hay > 0 ? `Quedan ${cantidadCon(libres.hay, articulo?.unidad)} libres` : "No queda nada libre"}: {libres.faltan === 1 ? "falta" : "faltan"} {cantidadCon(libres.faltan, articulo?.unidad)}.</span>
                ),
                menosDeLoServido && <span key="servido" className="mal">Ya han salido {cantidadCon(l.minima!, articulo?.unidad)}: no se pueden pedir menos.</span>,
                anulada > 0 && <span key="anulada">Ya no se {anulada === 1 ? "entrega" : "entregan"} {cantidadCon(anulada, articulo?.unidad)}{pedida?.motivoAnulada && `: ${pedida.motivoAnulada}`}</span>,
                periodica && llevaMarcas(l.descripcion) && periodica.textos[i] && <span key="texto">En la próxima: «{periodica.textos[i]}»</span>,
                esPeriodica && l.productoId && (
                  <select key="precio" className="precio-periodico" aria-label={`Qué precio lleva ${nombre} en cada factura`} value={l.segunTarifa ? "tarifa" : "fijo"}
                    onChange={(e) => { const t = l.tarifa; cambiar(l.clave, e.target.value === "tarifa" ? { ...(t && conElSuyo(l, t)), aMano: false, segunTarifa: true } : { segunTarifa: false }); }}>
                    <option value="fijo">Siempre este precio</option>
                    <option value="tarifa">El que tenga el cliente ese día</option>
                  </select>
                ),
                (esFactura || esPeriodica) && conRecargo && !l.productoId && (
                  <label key="servicio" className="casilla"><input type="checkbox" checked={!!l.servicio} onChange={(e) => cambiar(l.clave, { servicio: e.target.checked })} />Es un servicio: no lleva recargo de equivalencia</label>
                ),
                cerrada && <span key="factura">Facturado {l.facturada === l.cantidad ? "" : cantidad(l.facturada)}</span>,
              ].filter(Boolean);
              return (
                <tbody key={l.clave}>
                  <tr>
                    <td data-titulo="Artículo">
                      <div className="articulo-linea">
                        {cerrada ? <span>{l.descripcion}</span>
                          : <input aria-label={`Descripción de la línea ${n}`} maxLength={300} autoFocus={!l.productoId && l.clave === ultima} value={l.descripcion} onChange={(e) => cambiar(l.clave, { descripcion: e.target.value })}
                              onFocus={(e) => { descrita.current = { clave: l.clave, campo: e.target }; }} />}
                        {articulo && <span className="dato-menor"><Enlace a={`/productos/${l.productoId}`} className="mono">{articulo.referencia}</Enlace>{l.referenciaCliente && !l.tarifa?.delCliente && ` · Su ref. ${l.referenciaCliente}`}</span>}
                        {l.kit?.componentes.map((c) => <span key={c.productoId} className="dato-menor">{cantidadCon(Math.round(c.cantidad * (Number(l.cantidad) || 0) * 1000) / 1000, c.unidad)} · {c.descripcion}</span>)}
                        {!l.lote && !!guardada?.lotes.length && <span className="dato-menor">Salió del lote <span className="mono">{guardada.lotes.map((x) => (guardada.lotes.length > 1 ? `${x.lote} (${cantidad(x.cantidad)})` : x.lote)).join(", ")}</span></span>}
                      </div>
                    </td>
                    {hayLotes && (
                      <td data-titulo={llevaLotes ? "Lote" : undefined}>
                        {llevaLotes && (puedeCantidad ? (
                          <div className="articulo-linea">
                            <select className="de-donde" aria-label={`Lote de ${nombre}`} value={l.lote} onChange={(e) => cambiar(l.clave, { lote: e.target.value })}>
                              <option value="">El que toque</option>
                              {l.lote && !elegido && <option value={l.lote}>{l.lote}{hay.has(l.productoId) ? ": no queda" : ""}</option>}
                              {lotes.map((x) => <option key={x.lote} value={x.lote}>{describirLoteParaServir(x, articulo?.unidad)}</option>)}
                            </select>
                            <button type="button" className="enlace" aria-label={`Servir ${nombre} de otro lote más`} onClick={() => onCambio((antes) => partida(antes, l.clave, elegido?.cantidad ?? null))}>Servir de dos lotes</button>
                          </div>
                        ) : <span className="mono">{l.lote}</span>)}
                      </td>
                    )}
                    <td data-titulo="Cantidad" className="num">
                      {puedeCantidad ? (
                        <span className="cantidad-unidad">
                          <input type="number" step="any" min={0} className="num" aria-label={`Cantidad de ${nombre}`} aria-invalid={falta || seExcede || menosDeLoServido || undefined} autoFocus={!!l.productoId && l.clave === ultima} value={l.cantidad}
                            onChange={(e) => cambiar(l.clave, { cantidad: Number(e.target.value) })}
                            onKeyDown={(e) => {
                              if (e.key !== "Enter") return;
                              e.preventDefault();
                              document.getElementById("av_articulo")?.focus();
                            }} />
                          {articulo?.unidad && <span>{unidadPara(Number(l.cantidad) || 0, articulo.unidad)}</span>}
                        </span>
                      ) : cantidadCon(l.cantidad, articulo?.unidad)}
                    </td>
                    {algoServido && <td data-titulo="Servido" className="num">{pedida?.cantidadServida ? cantidad(pedida.cantidadServida) : ""}</td>}
                    {precioCerrado ? (
                      <>
                        <td data-titulo="Precio" className="num">{l.precioUnitario !== null && unitario(precioConLosSuyos(l), 6)}</td>
                        <td data-titulo="Dto. %" className="num">{l.descuento ? cantidad(l.descuento) : ""}</td>
                      </>
                    ) : (
                      <>
                        <td data-titulo="Precio" className="num"><input type="number" step="any" min={0} className="num" aria-label={`Precio de ${nombre}`} disabled={fijo} title={l.segunTarifa ? "Cada factura lleva el precio del día en que se emita" : fijo ? "Su tarifa no deja cambiar el precio en los documentos" : undefined} value={l.precioUnitario ?? ""} onChange={(e) => escribirPrecio(e.target.value)} /></td>
                        <td data-titulo="Dto. %" className="num"><input type="number" step="any" min={0} max={100} className="num corto" aria-label={`Descuento de ${nombre}`} disabled={fijo} value={l.descuento || ""} onChange={(e) => cambiar(l.clave, { descuento: Number(e.target.value), aMano: true })} /></td>
                      </>
                    )}
                    <td data-titulo="Impuesto">
                      {precioCerrado || (ivaRegimen && iva === ivaRegimen.codigo) ? <span title={ivaRegimen && iva === ivaRegimen.codigo ? ivaRegimen.nombre : undefined}>{etiquetaCorta(iva === ivaRegimen?.codigo ? ivaRegimen : impuestos.find((x) => x.codigo === iva) ?? { codigo: iva, porcentaje: 0 })}</span>
                        : <SelectorIva corto valor={iva} opciones={deVenta} nombre={`Impuesto de ${nombre}`} onCambio={(codigoIva) => cambiar(l.clave, { codigoIva })} />}
                    </td>
                    <td data-titulo="Base" className="num">{base === null ? <span className="mal">Sin precio</span> : dinero(base)}</td>
                    <td className="acciones-fila">
                      {puedeCantidad && !l.movida && (
                        <button type="button" className="btn small ghost" aria-label={`Quitar ${nombre}`} onClick={() => onCambio((antes) => antes.filter((x) => x.clave !== l.clave))}>Quitar</button>
                      )}
                    </td>
                  </tr>
                  {(notas.length > 0 || l.tarifa || !!suyos?.length) && (
                    <tr className="notas-linea">
                      <td colSpan={columnas}>
                        {notas}
                        {!!suyos?.length && <NotaCargos precio={(cargosCerrados ? precioConLosSuyos(l) : calculada?.precioUnitario) ?? null} cargos={suyos} />}
                        {l.tarifa && <NotaPrecio linea={l} onPoner={() => { const t = l.tarifa; if (t) onCambio((antes) => antes.map((x) => (x.clave === l.clave ? conElSuyo(x, t) : x))); }} />}
                      </td>
                    </tr>
                  )}
                </tbody>
              );
            })}
          </table>
        </div>
      )}
      {lineas.length > 0 && (
        <>
          {!!periodica?.marcas.length && (
            <p className="marcas-periodo">
              <span>Lo que cambia en cada factura se añade a la descripción:</span>
              {periodica.marcas.map((m) => <button key={m.marca} type="button" className="enlace" title={m.marca} onClick={() => ponerMarca(m.marca)}>{m.nombre}</button>)}
            </p>
          )}
          {!cargosCerrados && <CargosDocumento control={cargos} impuestos={impuestos} ivaRegimen={ivaRegimen} />}
          {pie ?? <TotalesEscritos totales={totales} previstos={cargos.previstos} alDia={cargos.alDia}
            impuesto={nombreImpuesto([...lineas.map((l) => ivaDeLinea(l, impuestos, ivaRegimen)), ...vanAparte(cargos.lista).map((c) => codigoIvaEfectivo(c.codigoIva, impuestos, ivaRegimen))])} />}
          {cargosCerrados && (
            <>
              <ResumenCargos cargos={cargosCerrados} />
              {cargosCerrados.length > 0 && <p className="nota-totales" role="note">Con algo ya {esPedido ? "entregado" : "facturado"}, los cargos y abonos no se cambian.</p>}
              <EnLaFactura cargos={cargos.enLaFactura} />
            </>
          )}
        </>
      )}
      {!pie && totales.plastico.cuota > 0 && <p className="nota-totales" role="note">En la factura se añaden {dinero(totales.plastico.cuota * (moneda.aplicado ?? 1))} del impuesto de los envases de plástico, por {cantidad(totales.plastico.kg)} kg.</p>}
    </>
  );
}
