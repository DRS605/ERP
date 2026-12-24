import { useMemo } from "react";
import { textoCuenta, CUENTA_DE_LA_EMPRESA, plazoEscrito, type PlazoEscrito } from "../lib/facturas";
import type { FacturaNuevaPrevista, FormularioNueva } from "../lib/facturaNueva";
import { importeEn, useMonedaEnUso } from "../lib/moneda";
import { nombreCuenta, PieVencimientos, useCuentasPropias } from "./CobroDeFactura";
import { Campo } from "./Ficha";

const LA_QUE_TOCA = "auto";

/** Cuándo vence la factura que se está escribiendo y en qué cuenta se ingresa: lo que diga su forma de pago, si no se cambia aquí. */
export function CobroFacturaNueva({ form, poner, prevista }: { form: Pick<FormularioNueva, "plazos" | "cuentaId">; poner: (cambio: Partial<Pick<FormularioNueva, "plazos" | "cuentaId">>) => void; prevista: FacturaNuevaPrevista | null }) {
  const cuentas = useCuentasPropias(true);
  const { divisa } = useMonedaEnUso();
  const propuestos = useMemo(() => (prevista?.vencimientos ?? []).map(plazoEscrito), [prevista]);
  const plazos = form.plazos ?? propuestos;
  const poneUno = (clave: string, cambio: Partial<PlazoEscrito>) => poner({ plazos: plazos.map((p) => (p.clave === clave ? { ...p, ...cambio } : p)) });
  const suya = prevista?.cuentaCobro;
  return !prevista ? <p className="vacio-ficha">Todavía no se factura nada.</p> : (
    <>
      <div className="rejilla">
        <Campo etiqueta="Se ingresa en" id="fn_cuenta" ancho={4}>
          <select id="fn_cuenta" value={form.cuentaId ?? LA_QUE_TOCA} onChange={(e) => poner({ cuentaId: e.target.value === LA_QUE_TOCA ? null : e.target.value })}>
            <option value={LA_QUE_TOCA}>{suya ? `La que le toca · ${textoCuenta(suya)}` : "Su forma de pago no se ingresa en cuenta"}</option>
            {cuentas.map((c) => <option key={c.id} value={c.id}>{nombreCuenta(c)}</option>)}
            {cuentas.length === 0 && <option value={CUENTA_DE_LA_EMPRESA}>La de los datos de la empresa</option>}
            <option value="">No se le dice ninguna cuenta</option>
          </select>
        </Campo>
      </div>
      <h3 className="seccion-ficha">Vencimientos</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-vencimientos" aria-label="Vencimientos de la factura">
          <thead><tr><th>Fecha</th><th className="num">{importeEn(divisa)}</th><th /></tr></thead>
          <tbody>
            {plazos.map((p, i) => (
              <tr key={p.clave}>
                <td data-titulo="Fecha"><input type="date" aria-label={`Fecha del vencimiento ${i + 1}`} min={prevista.fechaEmision} value={p.fecha} onChange={(e) => poneUno(p.clave, { fecha: e.target.value })} /></td>
                <td data-titulo="Importe" className="num"><input className="num" type="number" step="0.01" aria-label={`Importe del vencimiento ${i + 1}`} value={p.importe} onChange={(e) => poneUno(p.clave, { importe: e.target.value })} /></td>
                <td className="acciones-fila">{plazos.length > 1 && <button type="button" className="btn small terciario peligro" aria-label={`Quitar el vencimiento ${i + 1}`} onClick={() => poner({ plazos: plazos.filter((x) => x.clave !== p.clave) })}>Quitar</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <PieVencimientos plazos={plazos} total={prevista.total} otraFecha={prevista.fechaEmision} onCambio={(cambiados) => poner({ plazos: cambiados })}>
        {form.plazos && <button type="button" className="btn small terciario" onClick={() => poner({ plazos: null })}>Poner los de su forma de pago</button>}
      </PieVencimientos>
    </>
  );
}
