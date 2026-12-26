import { eur, eurPrecio, fecha } from "../lib/format";
import { DECIMALES_PRECIO } from "../lib/pedidosCompra";
import type { LineaPeticion } from "../lib/peticionesOferta";
import { redondear } from "../lib/redondeo";
import { cantidadCon } from "../lib/unidades";
import { DocumentosEnlazados, Enlace } from "./Enlace";
import { TotalDocumento } from "./TotalDocumento";

/** Las líneas de una petición de oferta que ya no se cambia, con los pedidos en los que está cada una y lo que falta por adjudicar. */
export function LineasPeticion({ lineas, abierta }: { lineas: LineaPeticion[]; abierta: boolean }) {
  const conPedidos = lineas.some((l) => l.pedidos.length > 0);
  const total = redondear(lineas.reduce((t, l) => t + redondear(l.cantidad * (l.precioReferencia ?? 0)), 0));
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Líneas">
          <thead><tr><th>Artículo</th><th className="num">Cantidad</th>{abierta && <th className="num">Por adjudicar</th>}{conPedidos && <th>Pedidos</th>}<th className="num">Precio de referencia</th><th className="num">Mejor precio</th></tr></thead>
          <tbody>
            {lineas.map((l) => (
              <tr key={l.id}>
                <td data-titulo="Artículo">
                  <div>
                    {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
                    {l.especificaciones && <span className="dato-menor">{l.especificaciones}</span>}
                    {l.solicitud && <span className="dato-menor"><DocumentosEnlazados documentos={[{ id: l.solicitud.id, numero: l.solicitud.numeroCompleto }]} base="/solicitudes-compra" /></span>}
                    {l.fechaNecesaria && <span className="dato-menor">Necesaria el {fecha(l.fechaNecesaria)}</span>}
                  </div>
                </td>
                <td data-titulo="Cantidad" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
                {abierta && <td data-titulo="Por adjudicar" className="num">{l.pendiente > 0 ? <strong>{cantidadCon(l.pendiente, l.unidad)}</strong> : <span className="pill ok">Adjudicado</span>}</td>}
                {conPedidos && (
                  <td data-titulo="Pedidos">
                    <div>
                      {l.pedidos.map((p) => (
                        <div key={p.id}><DocumentosEnlazados documentos={[{ id: p.id, numero: p.numero }]} base="/pedidos-compra" /><span className="dato-menor">{p.proveedor} · {cantidadCon(p.cantidad, l.unidad)}</span></div>
                      ))}
                    </div>
                  </td>
                )}
                <td data-titulo="Precio de referencia" className="num">{l.precioReferencia !== null && eurPrecio(l.precioReferencia, DECIMALES_PRECIO)}</td>
                <td data-titulo="Mejor precio" className="num">{l.mejorPrecio !== null && eurPrecio(l.mejorPrecio, DECIMALES_PRECIO)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {total > 0 && <div className="totales-documento"><TotalDocumento etiqueta="Importe de referencia sin impuestos" valor={eur(total)} fuerte /></div>}
    </>
  );
}
