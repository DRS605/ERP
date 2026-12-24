import { cantidad, fecha as fechaCorta } from "../lib/format";
import { useMonedaEnUso } from "../lib/moneda";
import type { PrecioDeLinea } from "../lib/preciosVenta";
import { explicaPrecio, textoPrecio } from "../lib/tarifas";

/** De dónde sale el precio de la línea y, si se ha puesto otro, cuál le toca. */
export function NotaPrecio({ linea, onPoner, children }: { linea: Pick<PrecioDeLinea, "tarifa" | "aMano">; onPoner: () => void; children?: React.ReactNode }) {
  const t = linea.tarifa;
  const { divisa } = useMonedaEnUso();
  return (
    <div className="nota-precio">
      {t && (
        <span>
          {explicaPrecio(t)}
          {t.cantidadDesde > 0 && `, desde ${cantidad(t.cantidadDesde)}`}
          {t.hasta && `, hasta el ${fechaCorta(t.hasta)}`}
          {linea.aMano && `: ${textoPrecio({ precio: t.precioSinDescuento, descuento: t.descuentoPorcentaje, variacion: 0 }, divisa)}`}
        </span>
      )}
      {t && linea.aMano && <button type="button" className="enlace" onClick={onPoner}>Indicar precio</button>}
      {t?.delCliente && <span>Ref. cliente {t.delCliente.codigo}</span>}
      {t?.faltaCambio && <span className="mal">Precio en {t.faltaCambio} no aplicado: sin tipo de cambio para esa fecha.</span>}
      {children}
    </div>
  );
}
