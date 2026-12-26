import { useState, type ReactNode } from "react";
import { api } from "../lib/cliente";
import { eur, eurPrecio, fecha, tantoPorCiento } from "../lib/format";
import { dineroEn, esEuro } from "../lib/moneda";
import { DECIMALES_PRECIO, situacionDeCompra } from "../lib/pedidosCompra";
import {
  adjudicadas, alMejorPrecio, costeCon, cuerpoAdjudicar, diferenciaDe, ofertasRecibidas, todoA, type Adjudicacion, type LineaPeticion, type Oferta, type PeticionOferta,
} from "../lib/peticionesOferta";
import { redondear } from "../lib/redondeo";
import type { PedidoHecho } from "../lib/solicitudesCompra";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";
import { DocumentosEnlazados, Enlace } from "./Enlace";

interface Props {
  peticion: PeticionOferta;
  /** Sigue abierta y el usuario gestiona las compras: se puede adjudicar. */
  puede: boolean;
  /** Se han creado los pedidos. */
  onAdjudicada: (pedidos: PedidoHecho[]) => void;
}

/** Los precios de cada proveedor, línea a línea y en euros, y a quién se le compra cada una. */
export function ComparativaOfertas({ peticion: p, puede, onAdjudicada }: Props) {
  const toast = useToast();
  const ofertas = ofertasRecibidas(p);
  const pendiente = p.lineas.some((l) => l.pendiente > 0);
  const [elegido, setElegido] = useState<Adjudicacion>({});
  const [repartidas, setRepartidas] = useState<Set<string>>(new Set());
  const [guardarPrecios, setGuardarPrecios] = useState(false);
  const [ocupado, setOcupado] = useState(false);
  const elige = puede && pendiente;

  const suyas = adjudicadas(p, elegido);
  const proveedores = new Set(suyas.map((x) => x.oferta.id)).size;
  const total = redondear(suyas.reduce((t, x) => t + x.importe, 0));
  const costes = ofertas.map((o) => costeCon(p, o));
  const vigentes = costes.filter((c, i): c is number => c !== null && !ofertas[i]?.caducada);
  const mejorCoste = vigentes.length > 0 ? Math.min(...vigentes) : null;
  const masBarata = mejorCoste === null ? undefined : ofertas[costes.indexOf(mejorCoste)];

  const todas = (como: Adjudicacion) => { setElegido(como); setRepartidas(new Set()); };
  const unaA = (l: LineaPeticion, o: Oferta) => setElegido((antes) => ({ ...antes, [l.id]: { [o.id]: String(l.pendiente) } }));
  const cantidadA = (l: LineaPeticion, o: Oferta, cantidad: string) => setElegido((antes) => ({ ...antes, [l.id]: { ...antes[l.id], [o.id]: cantidad } }));
  const repartir = (l: LineaPeticion, si: boolean) => {
    setRepartidas((antes) => { const ahora = new Set(antes); if (si) ahora.add(l.id); else ahora.delete(l.id); return ahora; });
    if (!si) setElegido((antes) => ({ ...antes, [l.id]: {} }));
  };
  async function adjudicar(confirmar: boolean) {
    setOcupado(true);
    try {
      const hechos = await api.post<PedidoHecho[]>(`/compras/peticiones-oferta/${p.id}/adjudicar`, cuerpoAdjudicar(suyas, confirmar, guardarPrecios));
      todas({});
      onAdjudicada(hechos);
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se han podido crear los pedidos.", "err");
    } finally {
      setOcupado(false);
    }
  }

  if (ofertas.length === 0) return <p className="vacio-ficha">Sin ofertas recibidas.</p>;
  return (
    <>
      {elige && (
        <div className="acciones-lista">
          <button type="button" className="btn small secondary" onClick={() => todas(alMejorPrecio(p))}>Mejor precio por línea</button>
          {masBarata && ofertas.length > 1 && <button type="button" className="btn small secondary" onClick={() => todas(todoA(p, masBarata))}>Oferta completa más económica</button>}
        </div>
      )}
      {suyas.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Adjudicación">
          <strong>{suyas.length} {suyas.length === 1 ? "línea" : "líneas"} · {proveedores} {proveedores === 1 ? "pedido" : "pedidos"} · {eur(total)}</strong>
          <button type="button" className="btn small" disabled={ocupado} onClick={() => void adjudicar(false)}>Adjudicar</button>
          <button type="button" className="btn small secondary" disabled={ocupado} onClick={() => void adjudicar(true)}>Adjudicar y confirmar</button>
          <button type="button" className="btn small ghost" onClick={() => todas({})}>Quitar la selección</button>
          <label className="casilla"><input type="checkbox" checked={guardarPrecios} onChange={(e) => setGuardarPrecios(e.target.checked)} /> Guardar los precios en los artículos</label>
        </div>
      )}
      <div className="tabla-desplazable">
        <table className="tabla-ficha comparativa" aria-label="Comparativa de ofertas">
          <thead>
            <tr>
              <th>Artículo</th><th className="num">Referencia</th>
              {ofertas.map((o) => (
                <th key={o.id} className="num">
                  {o.proveedor}
                  {o.caducada ? <span className="dato-menor mal">Caducada</span> : o.validaHasta && <span className="dato-menor">Hasta el {fecha(o.validaHasta)}</span>}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {p.lineas.map((l) => {
              const diferencia = diferenciaDe(l, elegido);
              const conAlgo = Object.values(elegido[l.id] ?? {}).some((c) => Number(c) > 0);
              const repartida = repartidas.has(l.id);
              return (
                <tr key={l.id}>
                  <td data-titulo="Artículo">
                    <div>
                      {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
                      <span className="dato-menor">{cantidadCon(l.cantidad, l.unidad)}{elige && l.pendiente > 0 && l.pendiente < l.cantidad && ` · Pendiente: ${cantidadCon(l.pendiente, l.unidad)}`}</span>
                      {l.pedidos.length > 0 && <span className="dato-menor"><DocumentosEnlazados documentos={l.pedidos.map((x) => ({ id: x.id, numero: x.numero }))} base="/pedidos-compra" /></span>}
                      {elige && l.pendiente > 0 && ofertas.length > 1 && <button type="button" className="enlace" aria-label={`${repartida ? "No repartir" : "Repartir"} ${l.descripcion}`} onClick={() => repartir(l, !repartida)}>{repartida ? "Un solo proveedor" : "Repartir"}</button>}
                      {conAlgo && diferencia !== 0 && <span className={`dato-menor${diferencia > 0 ? " mal" : ""}`}>{diferencia > 0 ? `${cantidadCon(diferencia, l.unidad)} más de lo pendiente` : `Sin adjudicar: ${cantidadCon(-diferencia, l.unidad)}`}</span>}
                    </div>
                  </td>
                  <td data-titulo="Referencia" className="num">{l.precioReferencia !== null && eurPrecio(l.precioReferencia, DECIMALES_PRECIO)}</td>
                  {ofertas.map((o) => (
                    <Celda key={o.id} linea={l} oferta={o} elige={elige && l.pendiente > 0} repartida={repartida} cantidad={elegido[l.id]?.[o.id] ?? ""} onElegir={() => unaA(l, o)} onCantidad={(c) => cantidadA(l, o, c)} />
                  ))}
                </tr>
              );
            })}
          </tbody>
          <tfoot>
            <Pie titulo="Portes" ofertas={ofertas} valor={(o) => o.portes > 0 && dineroEn(o.divisa).dinero(o.portes)} />
            <Pie titulo="Total en euros" ofertas={ofertas} fuerte valor={(o) => <>{eur(o.totalEuros)}{!esEuro(o.divisa) && <span className="dato-menor">{dineroEn(o.divisa).dinero(o.total)}</span>}{!o.completa && <span className="dato-menor mal">Oferta parcial</span>}</>} />
            <Pie titulo="Plazo de entrega" ofertas={ofertas} valor={(o) => o.plazoDias !== null && cantidadCon(o.plazoDias, "día")} />
            <Pie titulo="Forma de pago" ofertas={ofertas} valor={(o) => o.formaPago} />
            <Pie titulo="Incoterm" ofertas={ofertas} valor={(o) => o.incoterm} />
            <Pie titulo="Observaciones" ofertas={ofertas} valor={(o) => o.observaciones} />
          </tfoot>
        </table>
      </div>
      {p.mejorTotal > 0 && ofertas.length > 1 && <p className="nota-totales">Mejor precio por línea, sin portes: {eur(p.mejorTotal)}</p>}
    </>
  );
}

function Celda({ linea: l, oferta: o, elige, repartida, cantidad, onElegir, onCantidad }: {
  linea: LineaPeticion; oferta: Oferta; elige: boolean; repartida: boolean; cantidad: string; onElegir: () => void; onCantidad: (cantidad: string) => void;
}) {
  const x = o.precios.find((y) => y.lineaId === l.id);
  if (!x) return <td data-titulo={o.proveedor} className="num"><span className="dato-menor">Sin oferta</span></td>;
  const mejor = x.diferencia === 0;
  const bajoMinimo = x.cantidadMinima !== null && x.cantidadMinima > (Number(cantidad) || l.pendiente || l.cantidad);
  const detalle = [x.plazoDias !== null && cantidadCon(x.plazoDias, "día"), x.observaciones].filter(Boolean).join(" · ");
  const comprado = l.pedidos.filter((y) => y.ofertaId === o.id);
  const contenido = (
    <>
      <strong className={mejor ? "bien" : ""}>{eurPrecio(x.netoEuros, esEuro(o.divisa) ? DECIMALES_PRECIO : 4)}</strong>
      {!esEuro(o.divisa) && <span className="dato-menor">{dineroEn(o.divisa).unitario(x.precioNeto, DECIMALES_PRECIO)}</span>}
      {x.diferencia !== null && x.diferencia > 0 && <span className="dato-menor">+{tantoPorCiento(x.diferencia)}</span>}
      {x.cantidadMinima !== null && <span className={`dato-menor${bajoMinimo ? " mal" : ""}`}>Mínimo: {cantidadCon(x.cantidadMinima, l.unidad)}</span>}
      {detalle && <span className="dato-menor">{detalle}</span>}
      {comprado.map((y) => <span key={y.id} className={`pill ${situacionDeCompra({ situacion: y.situacion }).clase}`}>{cantidadCon(y.cantidad, l.unidad)}</span>)}
    </>
  );
  return (
    <td data-titulo={o.proveedor} className={`num${Number(cantidad) > 0 ? " adjudicada" : ""}`}>
      {!elige ? <div>{contenido}</div> : repartida ? (
        <div>{contenido}<input className="num corto" type="number" min={0} step="any" aria-label={`Cantidad de ${l.descripcion} para ${o.proveedor}`} value={cantidad} onChange={(e) => onCantidad(e.target.value)} /></div>
      ) : (
        <label className="elegir-oferta">
          <input type="radio" name={`adj_${l.id}`} aria-label={`${l.descripcion} a ${o.proveedor}`} checked={Number(cantidad) > 0} onChange={onElegir} />
          <span>{contenido}</span>
        </label>
      )}
    </td>
  );
}

function Pie({ titulo, ofertas, valor, fuerte }: { titulo: string; ofertas: Oferta[]; valor: (o: Oferta) => ReactNode; fuerte?: boolean }) {
  if (!ofertas.some((o) => valor(o))) return null;
  return (
    <tr className={fuerte ? "fuerte" : undefined}>
      <th scope="row" colSpan={2}>{titulo}</th>
      {ofertas.map((o) => { const suyo = valor(o); return <td key={o.id} data-titulo={o.proveedor} className={suyo ? "num" : "num sin-dato"}>{suyo && <div>{suyo}</div>}</td>; })}
    </tr>
  );
}
