import type { AlbaranCompra } from "../lib/albaranesCompra";
import { eur, eurPrecio } from "../lib/format";
import { redondear } from "../lib/redondeo";
import { cantidadCon } from "../lib/unidades";
import { Enlace } from "./Enlace";

/** El coste con el que está en el almacén la mercancía de un albarán de compra: el previsto al recibirla y lo que han cambiado las facturas. En euros. */
export function CosteDeEntrada({ albaran: a }: { albaran: AlbaranCompra }) {
  const ajustes = a.ajustesDeCoste ?? [];
  const suma = (importes: number[]) => redondear(importes.reduce((t, x) => t + x, 0));
  const filas = a.lineas.filter((l) => l.productoId).map((l) => {
    const suyos = suma(ajustes.filter((x) => x.lineaId === l.id).map((x) => x.importe));
    const total = l.sinPrecio || l.costeEntrada === null || l.costeEntrada === undefined ? null : redondear(l.costeEntrada * l.cantidad);
    return { l, suyos, total, previsto: total === null ? null : redondear(total - suyos) };
  });
  const [previsto, ajustado, total] = [suma(filas.map((f) => f.previsto ?? 0)), suma(filas.map((f) => f.suyos)), suma(filas.map((f) => f.total ?? 0))];
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas" aria-label="Coste de entrada">
          <thead><tr><th>Artículo</th><th className="num">Cantidad</th><th className="num">Coste previsto</th><th className="num">Ajustes</th><th className="num">Coste de entrada</th><th className="num">Por unidad</th></tr></thead>
          <tbody>
            {filas.map(({ l, suyos, total: suyo, previsto: esperado }) => (
              <tr key={l.id}>
                <td data-titulo="Artículo"><Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace></td>
                <td data-titulo="Cantidad" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
                <td data-titulo="Coste previsto" className="num">{esperado === null ? <span className="mal">Sin precio</span> : eur(esperado)}</td>
                <td data-titulo="Ajustes" className="num">{suyos !== 0 && eur(suyos)}</td>
                <td data-titulo="Coste de entrada" className="num">{suyo !== null && eur(suyo)}</td>
                <td data-titulo="Por unidad" className="num">{suyo !== null && eurPrecio(l.costeEntrada!)}</td>
              </tr>
            ))}
          </tbody>
          {filas.length > 1 && <tfoot><tr><td><strong>Total</strong></td><td /><td data-titulo="Coste previsto" className="num">{eur(previsto)}</td><td data-titulo="Ajustes" className="num">{ajustado !== 0 && eur(ajustado)}</td><td data-titulo="Coste de entrada" className="num">{eur(total)}</td><td /></tr></tfoot>}
        </table>
      </div>
      {ajustes.length > 0 && (
        <>
          <h3 className="seccion-ficha">Ajustes por facturas</h3>
          <table className="tabla-ficha tabla-lineas" aria-label="Ajustes por facturas">
            <thead><tr><th>Factura</th><th>Concepto</th><th>Artículo</th><th className="num">Importe</th></tr></thead>
            <tbody>
              {ajustes.map((x) => (
                <tr key={`${x.facturaId}·${x.origen}·${x.concepto}·${x.lineaId}`}>
                  <td data-titulo="Factura"><Enlace a={`/facturas-compra/${x.facturaId}`} className="mono">{x.factura}</Enlace></td>
                  <td data-titulo="Concepto">{x.concepto}</td>
                  <td data-titulo="Artículo">{a.lineas.find((l) => l.id === x.lineaId)?.descripcion}</td>
                  <td data-titulo="Importe" className="num">{eur(x.importe)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </>
  );
}
