import { useState } from "react";
import type { Articulo } from "../lib/articulos";
import { api } from "../lib/cliente";
import { eur, eurPrecio, fecha } from "../lib/format";
import { conUnidad, DECIMALES_PRECIO, useArticulosDeLineas, usePropuestaCompra, type ProductoCompra } from "../lib/pedidosCompra";
import { conArticuloSolicitado, conPrecioPropuesto, importeSolicitado, lineaSolicitudVacia, totalSolicitado, veTodas, type LineaSolicitud, type LineaSolicitudEscrita } from "../lib/solicitudesCompra";
import { sesion } from "../lib/sesion";
import type { Proveedor } from "../lib/tipos";
import { cantidadCon, useUnidades, type UnidadMedida } from "../lib/unidades";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { DocumentosEnlazados, Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { UnidadDeLinea } from "./LineasCompra";
import { ProveedorSugerido } from "./ProveedorSugerido";
import { TotalDocumento } from "./TotalDocumento";

interface Props {
  lineas: LineaSolicitudEscrita[];
  onCambio: (cambio: (antes: LineaSolicitudEscrita[]) => LineaSolicitudEscrita[]) => void;
  /** La de la solicitud: con ella se buscan los precios. */
  fecha: string;
  /** Es una petición de oferta: sin proveedor por línea, con especificaciones y con lo que se paga ahora como referencia. */
  enPeticion?: boolean;
}

/** Los artículos que se solicitan, del catálogo o escritos. */
export function LineasSolicitud({ lineas, onCambio, fecha: dia, enPeticion = false }: Props) {
  const unidades = useUnidades() ?? [];
  const [busquedas, setBusquedas] = useState(0);
  const [ultima, setUltima] = useState("");
  const articuloDe = useArticulosDeLineas(lineas);
  // Quien no puede consultar el catálogo describe lo que necesita.
  const conArticulos = sesion.tienePermiso("producto.leer");

  function anadir(nueva: LineaSolicitudEscrita) {
    onCambio((antes) => [...antes, nueva]);
    setUltima(nueva.clave);
    setBusquedas((n) => n + 1);
  }
  const cambiar = (clave: string) => (como: (l: LineaSolicitudEscrita) => LineaSolicitudEscrita) => onCambio((antes) => antes.map((x) => (x.clave === clave ? como(x) : x)));
  function elegir(a: Articulo) {
    const nueva = conArticuloSolicitado(a);
    anadir(nueva);
    // El proveedor habitual del artículo, para quien puede consultarlo; a los demás se lo pone el servidor.
    if (a.proveedorHabitualId && !enPeticion && veTodas()) {
      api.get<Proveedor>(`/proveedores/${a.proveedorHabitualId}`)
        .then((p) => p?.activo !== false && cambiar(nueva.clave)((l) => (l.proveedorAMano ? l : { ...l, proveedorId: p.id, proveedorTexto: p.nombre }))).catch(() => undefined);
    }
  }
  const total = totalSolicitado(lineas);
  return (
    <>
      <div className="rejilla anadir-lineas">
        {conArticulos && <Campo etiqueta="Añadir un artículo" id="ls_articulo" ancho={4}><BuscadorArticulo key={busquedas} id="ls_articulo" uso="Compra" onElegir={elegir} /></Campo>}
        <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small secondary" onClick={() => anadir(lineaSolicitudVacia())}>{conArticulos ? "Línea sin artículo" : "Añadir línea"}</button></div>
      </div>
      {lineas.length === 0 ? <p className="vacio-ficha">Sin líneas.</p> : (
        <>
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-lineas lineas-albaran lineas-compra" aria-label="Líneas">
              <thead>
                <tr><th>Artículo</th><th className="num">Cantidad</th>{!enPeticion && <th>Proveedor sugerido</th>}<th className="num">{enPeticion ? "Precio de referencia" : "Precio estimado"}</th><th className="num">Importe</th><th aria-label="Acciones" /></tr>
              </thead>
              {lineas.map((l, i) => (
                <Linea key={l.clave} linea={l} n={i + 1} articulo={articuloDe(l)} nueva={l.clave === ultima} unidades={unidades} dia={dia} enPeticion={enPeticion} onCambio={cambiar(l.clave)} onQuitar={() => onCambio((antes) => antes.filter((x) => x.clave !== l.clave))} />
              ))}
            </table>
          </div>
          {total > 0 && <div className="totales-documento"><TotalDocumento etiqueta={enPeticion ? "Importe de referencia sin impuestos" : "Total estimado sin impuestos"} valor={eur(total)} fuerte /></div>}
        </>
      )}
    </>
  );
}

function Linea({ linea: l, n, articulo, nueva, unidades, dia, enPeticion, onCambio, onQuitar }: {
  linea: LineaSolicitudEscrita; n: number; articulo: ProductoCompra | undefined; nueva: boolean; unidades: UnidadMedida[]; dia: string; enPeticion: boolean;
  onCambio: (como: (l: LineaSolicitudEscrita) => LineaSolicitudEscrita) => void; onQuitar: () => void;
}) {
  const [conFecha, setConFecha] = useState(!!l.fechaNecesaria);
  const [conDetalle, setConDetalle] = useState(!!l.especificaciones);
  const suPrecio = enPeticion ? "Precio de referencia" : "Precio estimado";
  const nombre = l.descripcion.trim() || `la línea ${n}`;
  const poner = (campos: Partial<LineaSolicitudEscrita>, aMano?: LineaSolicitudEscrita["aMano"]) => onCambio((x) => ({ ...x, ...campos, aMano: { ...x.aMano, ...aMano } }));
  const pedida = Number(l.cantidad) || 0;
  usePropuestaCompra(l.productoId && pedida > 0 && !l.aMano.precio && veTodas() ? { productoId: l.productoId, proveedorId: l.proveedorId, cantidad: pedida, unidad: l.aMano.unidad ? l.unidad : null, fecha: dia } : null,
    (p) => onCambio((x) => conPrecioPropuesto(x, p)), () => onCambio((x) => ({ ...x, leyendo: true })));
  return (
    <tbody>
      <tr>
        <td data-titulo="Artículo">
          <div className="articulo-linea">
            <input aria-label={`Descripción de la línea ${n}`} maxLength={200} autoFocus={nueva && !l.productoId} value={l.descripcion} onChange={(e) => poner({ descripcion: e.target.value })} />
            <span className="sus-referencias">
              {articulo && <Enlace a={`/productos/${articulo.id}`} className="mono">{articulo.referencia}</Enlace>}
              {!conFecha && <button type="button" className="enlace" aria-label={`Fecha necesaria de ${nombre}`} onClick={() => setConFecha(true)}>Fecha necesaria</button>}
              {enPeticion && !conDetalle && <button type="button" className="enlace" aria-label={`Especificaciones de ${nombre}`} onClick={() => setConDetalle(true)}>Especificaciones</button>}
              {l.solicitud && <Enlace a={`/solicitudes-compra/${l.solicitud.id}`} className="mono">{l.solicitud.numero}</Enlace>}
            </span>
          </div>
        </td>
        <td data-titulo="Cantidad" className="num">
          <span className="cantidad-unidad">
            <input className="num" type="number" step="any" min={0} aria-label={`Cantidad de ${nombre}`} autoFocus={nueva && !!l.productoId} value={l.cantidad} onChange={(e) => poner({ cantidad: e.target.value })}
              onKeyDown={(e) => {
                if (e.key !== "Enter") return;
                e.preventDefault();
                document.getElementById("ls_articulo")?.focus();
              }} />
            <UnidadDeLinea linea={l} nombre={nombre} articulo={articulo} fija={false} unidades={unidades} onCambio={(u) => onCambio((x) => conUnidad(x, u, articulo))} />
          </span>
        </td>
        {!enPeticion && <td data-titulo="Proveedor sugerido"><ProveedorSugerido etiqueta={`Proveedor sugerido de ${nombre}`} texto={l.proveedorTexto} onCambio={(p) => poner({ ...p, proveedorAMano: true })} /></td>}
        <td data-titulo={suPrecio} className="num">
          <input className="num precio" type="number" step="any" min={0} aria-label={`${suPrecio} de ${nombre}`} value={l.precioUnitario} onChange={(e) => poner({ precioUnitario: e.target.value }, { precio: e.target.value !== "" })} />
        </td>
        <td data-titulo="Importe" className="num">{l.precioUnitario !== "" && eur(importeSolicitado(l))}</td>
        <td className="acciones-fila"><button type="button" className="btn small ghost" onClick={onQuitar} aria-label={`Quitar ${nombre}`}>Quitar</button></td>
      </tr>
      {(conFecha || conDetalle) && (
        <tr className="notas-linea">
          <td colSpan={enPeticion ? 5 : 6}>
            {conFecha && (
              <div className="mas-de-linea">
                <label>Fecha necesaria <input type="date" aria-label={`Fecha necesaria de ${nombre}`} min={dia} value={l.fechaNecesaria} onChange={(e) => poner({ fechaNecesaria: e.target.value })} /></label>
                <button type="button" className="btn small ghost" aria-label={`Quitar la fecha de ${nombre}`} onClick={() => { setConFecha(false); poner({ fechaNecesaria: "" }); }}>{enPeticion ? "Según petición" : "Según solicitud"}</button>
              </div>
            )}
            {conDetalle && (
              <label className="especificaciones-linea">Especificaciones <textarea rows={2} maxLength={500} aria-label={`Especificaciones de ${nombre}`} value={l.especificaciones ?? ""} onChange={(e) => poner({ especificaciones: e.target.value })} /></label>
            )}
          </td>
        </tr>
      )}
    </tbody>
  );
}

/** Lo solicitado cuando ya no se cambia, con lo pedido de cada línea y lo que falta. */
export function LineasSolicitadas({ lineas, total, aprobada, onCerrar, onReabrir }: {
  lineas: LineaSolicitud[]; total: number;
  /** Ya se puede pedir: con las cantidades pedidas y pendientes. */
  aprobada: boolean;
  onCerrar?: (l: LineaSolicitud) => void; onReabrir?: (l: LineaSolicitud) => void;
}) {
  const conAcciones = aprobada && !!(onCerrar || onReabrir) && lineas.some((l) => l.pendiente > 0 || l.cerrada > 0);
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Líneas">
          <thead>
            <tr>
              <th>Artículo</th><th className="num">Solicitado</th>{aprobada && <><th className="num">Pendiente</th><th>Pedidos</th></>}<th className="num">Precio estimado</th><th className="num">Importe</th>{conAcciones && <th aria-label="Acciones" />}
            </tr>
          </thead>
          <tbody>
            {lineas.map((l) => (
              <tr key={l.id}>
                <td data-titulo="Artículo">
                  <div>
                    {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
                    {l.proveedorTexto && <span className="dato-menor">{l.proveedorId ? <Enlace a={`/proveedores/${l.proveedorId}`}>{l.proveedorTexto}</Enlace> : l.proveedorTexto}</span>}
                    {l.fechaNecesaria && <span className="dato-menor">Necesaria el {fecha(l.fechaNecesaria)}</span>}
                    {!!l.peticionesOferta?.length && veTodas() && <span className="dato-menor">Ofertas: <DocumentosEnlazados documentos={l.peticionesOferta.map((o) => ({ id: o.id, numero: o.numeroCompleto }))} base="/peticiones-oferta" /></span>}
                  </div>
                </td>
                <td data-titulo="Solicitado" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
                {aprobada && (
                  <>
                    <td data-titulo="Pendiente" className="num">
                      <div>{l.pendiente > 0 ? <strong>{cantidadCon(l.pendiente, l.unidad)}</strong> : l.cerrada > 0 ? <span className="pill">Cerrado</span> : <span className="pill ok">Pedido</span>}
                        {l.cerrada > 0 && <span className="dato-menor">Cerrado: {cantidadCon(l.cerrada, l.unidad)}{l.motivoCerrada && ` · ${l.motivoCerrada}`}</span>}</div>
                    </td>
                    <td data-titulo="Pedidos">
                      <div>
                        {l.pedidos.map((p) => (
                          <div key={p.id}>
                            {veTodas() ? <DocumentosEnlazados documentos={[{ id: p.id, numero: p.numero }]} base="/pedidos-compra" /> : <span className="mono">{p.numero}</span>}
                            <span className="dato-menor">{cantidadCon(p.cantidad, l.unidad)}{p.recibida >= p.cantidad ? " · Recibido" : p.recibida > 0 ? ` · Recibido ${cantidadCon(p.recibida, l.unidad)}` : p.prevista ? ` · Previsto el ${fecha(p.prevista)}` : ""}</span>
                          </div>
                        ))}
                      </div>
                    </td>
                  </>
                )}
                <td data-titulo="Precio estimado" className="num">{l.precioEstimado !== null && eurPrecio(l.precioEstimado, DECIMALES_PRECIO)}</td>
                <td data-titulo="Importe" className="num">{l.precioEstimado !== null && eur(l.importe)}</td>
                {conAcciones && (
                  <td className="acciones-fila">
                    {l.pendiente > 0 && onCerrar && <button type="button" className="btn small ghost" aria-label={`Cerrar el pendiente de ${l.descripcion}`} onClick={() => onCerrar(l)}>Cerrar</button>}
                    {l.cerrada > 0 && onReabrir && <button type="button" className="btn small ghost" aria-label={`Reabrir ${l.descripcion}`} onClick={() => onReabrir(l)}>Reabrir</button>}
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {total > 0 && <div className="totales-documento"><TotalDocumento etiqueta="Total estimado sin impuestos" valor={eur(total)} fuerte /></div>}
    </>
  );
}
