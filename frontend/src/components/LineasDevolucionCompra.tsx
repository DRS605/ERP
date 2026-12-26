import { Fragment } from "react";
import {
  CAUSAS_DEVOLUCION_COMPRA, conCantidad, conLote, cuanto, enteraDe, nombreCausa, parteDe, porSerie, problemaDe, sueltoDe, valorDevuelto,
  type AlbaranPorDevolver, type ArticuloSuelto, type CausaDevolucionCompra, type FormularioDevolucionCompra, type LineaPorDevolver, type ParteDevuelta,
} from "../lib/devolucionesCompra";
import { cantidad, fecha } from "../lib/format";
import { dineroEn, simboloDe } from "../lib/moneda";
import { DECIMALES_PRECIO, textoDescuento } from "../lib/pedidosCompra";
import type { Opcion } from "../lib/tipos";
import { cantidadCon } from "../lib/unidades";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { Enlace } from "./Enlace";
import { Campo, SelectorMaestro } from "./Ficha";

interface Props {
  /** Los que se están viendo, con lo que queda por devolver de cada uno. */
  albaranes: AlbaranPorDevolver[];
  form: FormularioDevolucionCompra;
  poner: (cambio: Partial<FormularioDevolucionCompra>) => void;
  almacenes: Opcion[];
  /** La moneda de la devolución. */
  divisa: string;
  /** Se pueden añadir artículos de los que no hay albarán: hace falta un proveedor con ficha. */
  conSueltos: boolean;
}

/** La mercancía recibida del proveedor, por albaranes: al indicar cuánto se devuelve de una línea se dice de qué lotes y, si no es la de toda la devolución, por qué causa. */
export function LineasDevolucionCompra({ albaranes, form, poner, almacenes, divisa, conSueltos }: Props) {
  // Lo que ya se devuelve se ve siempre, aunque se esté buscando otra cosa.
  const vistos: AlbaranPorDevolver[] = [...albaranes];
  for (const p of form.partes) {
    const suyo = vistos.findIndex((a) => a.id === p.albaran.id);
    if (suyo < 0) vistos.push({ ...p.albaran, lineas: [p.linea] });
    else if (!vistos[suyo].lineas.some((l) => l.lineaAlbaranId === p.linea.lineaAlbaranId)) vistos[suyo] = { ...vistos[suyo], lineas: [...vistos[suyo].lineas, p.linea] };
  }
  const puesta = (l: LineaPorDevolver) => {
    const p = form.partes.find((x) => x.linea.lineaAlbaranId === l.lineaAlbaranId);
    return p && { ...p, linea: l };
  };
  const cambiar = (nueva: ParteDevuelta) => {
    const suya = form.partes.some((p) => p.linea.lineaAlbaranId === nueva.linea.lineaAlbaranId);
    poner({ partes: suya ? form.partes.map((p) => (p.linea.lineaAlbaranId === nueva.linea.lineaAlbaranId ? nueva : p)) : [...form.partes, nueva] });
  };
  const todoDe = (a: AlbaranPorDevolver) =>
    poner({ partes: [...form.partes.filter((p) => p.albaran.id !== a.id), ...a.lineas.map((l) => ({ ...enteraDe(a, l), causa: puesta(l)?.causa ?? "" as const, almacenId: puesta(l)?.almacenId ?? "" })).filter((p) => cuanto(p) > 0)] });
  const { dinero } = dineroEn(divisa);
  const valor = valorDevuelto(form);
  return (
    <>
      {vistos.length === 0 && form.sueltos.length === 0 ? <p className="vacio-ficha">Sin mercancía recibida pendiente de devolver.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas lineas-devolucion" aria-label="Mercancía recibida">
            <thead><tr><th>Artículo</th><th className="num">Recibido</th><th className="num">Devuelto</th><th className="num">Existencias</th><th className="num">Precio</th><th className="num">Devolver</th></tr></thead>
            <tbody>
              {vistos.map((a) => (
                <Fragment key={a.id}>
                  <tr className="grupo-documento">
                    <th colSpan={6} scope="rowgroup">
                      Albarán <Enlace a={`/albaranes-compra/${a.id}`} className="mono entero">{a.numeroCompleto}</Enlace>
                      <span className="dato">{fecha(a.fecha)}</span>
                      {a.referencia && <span className="dato">Nº del proveedor <span className="mono">{a.referencia}</span></span>}
                      <button type="button" className="enlace dato" aria-label={`Devolver todo el albarán ${a.numeroCompleto}`} onClick={() => todoDe(a)}>Devolver todo</button>
                    </th>
                  </tr>
                  {a.lineas.map((l) => <LineaRecibida key={l.lineaAlbaranId} albaran={a} linea={l} parte={puesta(l)} almacenes={almacenes} onCambio={cambiar} />)}
                </Fragment>
              ))}
              {form.sueltos.length > 0 && <tr className="grupo-documento"><th colSpan={6} scope="rowgroup">Artículos sin albarán</th></tr>}
              {form.sueltos.map((s) => (
                <Suelto key={s.clave} suelto={s} almacenes={almacenes} divisa={divisa} onCambio={(c) => poner({ sueltos: form.sueltos.map((x) => (x.clave === s.clave ? { ...x, ...c } : x)) })}
                  onQuitar={() => poner({ sueltos: form.sueltos.filter((x) => x.clave !== s.clave) })} />
              ))}
            </tbody>
          </table>
        </div>
      )}
      {conSueltos && (
        <div className="anadir-lineas rejilla">
          <Campo etiqueta="Artículo sin albarán" id="dp_suelto" ancho={3}><BuscadorArticulo id="dp_suelto" uso="Compra" onElegir={(x) => poner({ sueltos: [...form.sueltos, sueltoDe(x)] })} /></Campo>
        </div>
      )}
      {valor > 0 && <p className="nota-totales">Valor de la mercancía devuelta <strong>{dinero(valor)}</strong> sin impuestos.</p>}
    </>
  );
}

function LineaRecibida({ albaran: a, linea: l, parte: p, almacenes, onCambio }: { albaran: AlbaranPorDevolver; linea: LineaPorDevolver; parte?: ParteDevuelta; almacenes: Opcion[]; onCambio: (p: ParteDevuelta) => void }) {
  const actual = p ?? parteDe(a, l);
  const problema = p ? problemaDe(p) : "";
  const { unitario } = dineroEn(a.divisa);
  return (
    <>
      <tr>
        <td data-titulo="Artículo">
          <div>
            {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
            {l.referenciaProveedor && <span className="dato-menor">Ref. proveedor <span className="mono">{l.referenciaProveedor}</span></span>}
            {l.facturada > 0 && l.facturada < l.recibida && <span className="dato-menor">Facturado: {cantidad(l.facturada)}</span>}
            {l.facturada === 0 && <span className="dato-menor">Sin facturar</span>}
          </div>
        </td>
        <td data-titulo="Recibido" className="num">{cantidadCon(l.recibida, l.unidad)}</td>
        <td data-titulo="Devuelto" className="num">{l.devuelta ? cantidad(l.devuelta) : ""}</td>
        <td data-titulo="Existencias" className="num">{l.existencias === null ? "" : cantidadCon(l.existencias, l.unidadStock)}</td>
        <td data-titulo="Precio" className="num">
          <div>{l.sinPrecio ? <span className="mal">Sin precio</span> : unitario(l.precioUnitario, DECIMALES_PRECIO)}{textoDescuento(l.descuento, l.descuento2) && <span className="dato-menor">Dto. {textoDescuento(l.descuento, l.descuento2)} %</span>}</div>
        </td>
        <td data-titulo="Devolver" className="num">
          <input type="number" step="any" min={0} max={l.devolvible} className="num" aria-label={`Cantidad a devolver de ${l.descripcion}`} aria-invalid={!!problema || undefined} disabled={l.devolvible <= 0 && !p}
            value={p?.cantidad ?? ""} onChange={(e) => onCambio(conCantidad(actual, e.target.value))} />
          {problema && <span className="dato-menor mal" role="alert">{problema}</span>}
        </td>
      </tr>
      {p && cuanto(p) > 0 && (
        <tr className="notas-linea">
          <td colSpan={6}>
            {l.lotes.length > 0 && <LotesDevueltos parte={p} onCambio={onCambio} />}
            <div className="rejilla como-vuelve">
              <DeSuLinea id={`dp_${l.lineaAlbaranId}`} causa={p.causa} almacenId={p.almacenId} almacenes={almacenes} onCambio={(c) => onCambio({ ...p, ...c })} />
            </div>
          </td>
        </tr>
      )}
    </>
  );
}

/** Si una línea sale por otra causa o de otro almacén que las demás. */
function DeSuLinea({ id, causa, almacenId, almacenes, onCambio }: { id: string; causa: string; almacenId: string; almacenes: Opcion[]; onCambio: (cambio: { causa?: CausaDevolucionCompra | ""; almacenId?: string }) => void }) {
  return (
    <>
      <Campo etiqueta="Causa de la línea" id={`${id}_causa`} ancho={3}>
        <select id={`${id}_causa`} value={causa} onChange={(e) => onCambio({ causa: e.target.value as CausaDevolucionCompra | "" })}>
          <option value="">Según devolución</option>
          {CAUSAS_DEVOLUCION_COMPRA.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
        </select>
      </Campo>
      {almacenes.length > 1 && (
        <Campo etiqueta="Almacén de la línea" id={`${id}_almacen`} ancho={3}>
          <SelectorMaestro id={`${id}_almacen`} valor={almacenId} opciones={almacenes} onCambio={(x) => onCambio({ almacenId: x })} vacioTexto="Según devolución" />
        </Campo>
      )}
    </>
  );
}

/** De qué lotes o números de serie es lo que se devuelve. Con uno solo no hay nada que elegir. */
function LotesDevueltos({ parte: p, onCambio }: { parte: ParteDevuelta; onCambio: (p: ParteDevuelta) => void }) {
  const { linea: l } = p;
  if (l.lotes.length === 1) return <p className="lotes-devueltos">Lote <span className="mono">{l.lotes[0].codigo}</span>{l.lotes[0].caducidad && ` · Caducidad ${fecha(l.lotes[0].caducidad)}`}</p>;
  const series = porSerie(l);
  return (
    <div className="lotes-devueltos" role="group" aria-label={series ? "Números de serie devueltos" : "Lotes devueltos"}>
      <span className="su-titulo">{series ? "Números de serie devueltos" : "Lotes devueltos"}</span>
      {l.lotes.map((x) => series ? (
        <label key={x.codigo} className="casilla">
          <input type="checkbox" checked={Number(p.lotes[x.codigo]) > 0} onChange={(e) => onCambio(conLote(p, x.codigo, e.target.checked ? "1" : ""))} />
          <span className="mono">{x.codigo}</span>
        </label>
      ) : (
        <label key={x.codigo} className="lote-devuelto">
          <span><span className="mono">{x.codigo}</span><span className="dato-menor">{x.caducidad && `Caducidad ${fecha(x.caducidad)} · `}Existencias: {cantidadCon(x.existencias, l.unidadStock)}</span></span>
          <input type="number" step="any" min={0} max={x.devolvible} className="num" aria-label={`Cantidad del lote ${x.codigo}`} aria-invalid={Number(p.lotes[x.codigo]) > x.devolvible || undefined} value={p.lotes[x.codigo] ?? ""}
            onChange={(e) => onCambio(conLote(p, x.codigo, e.target.value))} />
        </label>
      ))}
    </div>
  );
}

/** Mercancía de la que no hay albarán registrado. */
function Suelto({ suelto: s, almacenes, divisa, onCambio, onQuitar }: { suelto: ArticuloSuelto; almacenes: Opcion[]; divisa: string; onCambio: (cambio: Partial<ArticuloSuelto>) => void; onQuitar: () => void }) {
  const simbolo = simboloDe(divisa);
  return (
    <>
      <tr>
        <td data-titulo="Artículo"><div><Enlace a={`/productos/${s.productoId}`}>{s.descripcion}</Enlace> <button type="button" className="enlace" aria-label={`Quitar ${s.descripcion}`} onClick={onQuitar}>Quitar</button></div></td>
        <td colSpan={3} className="otra-parte">{s.unidad}</td>
        <td data-titulo="Precio" className="num">
          <input type="number" step="any" min={0} className="num" aria-label={`Precio de ${s.descripcion}, en ${simbolo}`} value={s.precio} onChange={(e) => onCambio({ precio: e.target.value })} />
          {s.precio.trim() === "" && <span className="dato-menor">Según proveedor</span>}
        </td>
        <td data-titulo="Devolver" className="num"><input type="number" step="any" min={0} className="num" aria-label={`Cantidad a devolver de ${s.descripcion}`} value={s.cantidad} onChange={(e) => onCambio({ cantidad: e.target.value })} /></td>
      </tr>
      <tr className="notas-linea">
        <td colSpan={6}>
          <div className="rejilla como-vuelve">
            {s.conLotes && <Campo etiqueta="Lote o números de serie" id={`dp_${s.clave}_lote`} ancho={6}><input id={`dp_${s.clave}_lote`} className="mono" value={s.lote} onChange={(e) => onCambio({ lote: e.target.value })} /></Campo>}
            <DeSuLinea id={`dp_${s.clave}`} causa={s.causa} almacenId={s.almacenId} almacenes={almacenes} onCambio={onCambio} />
          </div>
        </td>
      </tr>
    </>
  );
}

/** La causa de una línea ya guardada, si no es la de la devolución. */
export const causaDeLinea = (causa: string | null | undefined, deLaDevolucion: string) => (causa && causa !== deLaDevolucion ? nombreCausa(causa) : "");
