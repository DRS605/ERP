import type { Dispatch, SetStateAction } from "react";
import type { FamiliaArticulo, FormularioArticulo } from "../lib/articulos";
import { esIgic, etiquetaImpuesto, impuestoDeCompra, impuestosDeCompra, impuestosDeVenta, type Impuesto } from "../lib/impuestos";
import { Campo } from "./Ficha";
import { SelectorIva } from "./SelectorIva";

interface Props {
  form: FormularioArticulo;
  onForm: Dispatch<SetStateAction<FormularioArticulo>>;
  impuestos: Impuesto[];
  familia?: FamiliaArticulo;
  nuevo: boolean;
  /** Código con el que se vende: el elegido o el que le tocará al darlo de alta. */
  ivaVenta: string;
  /** Texto de la opción sin elegir del IVA de venta (solo en un artículo nuevo). */
  vacioVenta?: string;
}

/** Pestaña «Fiscal» del artículo: IVA de venta y de compra, recargo de equivalencia y con qué IVA sale en cada documento. */
export function FiscalArticulo({ form, onForm, impuestos, familia, nuevo, ivaVenta, vacioVenta }: Props) {
  const set = (cambios: Partial<FormularioArticulo>) => onForm((f) => ({ ...f, ...cambios }));
  const buscar = (codigo: string) => impuestos.find((i) => i.codigo === codigo);
  const nombre = (codigo: string) => { const i = buscar(codigo); return i ? etiquetaImpuesto(i) : codigo; };

  // Sin IVA de compra: un artículo nuevo que toma el IVA de su familia toma también el de compra; si no, el de venta.
  const compraFamilia = nuevo && !form.codigoIva ? familia?.efectivos?.codigoIvaCompra : null;
  const compraDeducida = impuestoDeCompra(ivaVenta, impuestos)?.codigo;
  const ivaCompra = form.codigoIvaCompra || compraFamilia || compraDeducida;
  const vacioCompra = compraFamilia ? `El de la familia (${compraFamilia})` : compraDeducida ? `El de venta (${compraDeducida})` : "El del proveedor o el general";

  const venta = buscar(ivaVenta);
  const puedeRecargo = form.clase !== "Servicio" && !esIgic(ivaVenta);
  const recargo = puedeRecargo && !form.sinRecargo ? venta?.recargoEquivalencia ?? 0 : 0;

  const otraVenta = !nuevo && familia?.efectivos?.codigoIva && familia.efectivos.codigoIva !== form.codigoIva ? familia.efectivos.codigoIva : null;
  const otraCompra = !nuevo && familia?.efectivos?.codigoIvaCompra && familia.efectivos.codigoIvaCompra !== (form.codigoIvaCompra || ivaCompra) ? familia.efectivos.codigoIvaCompra : null;

  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="IVA de venta" id="ar_iva_venta" ancho={3}>
          <SelectorIva id="ar_iva_venta" valor={form.codigoIva} opciones={impuestosDeVenta(impuestos)} vacio={vacioVenta} onCambio={(codigoIva) => set({ codigoIva })} />
        </Campo>
        <Campo etiqueta="IVA de compra" id="ar_iva_compra" ancho={3}>
          <SelectorIva id="ar_iva_compra" valor={form.codigoIvaCompra} opciones={impuestosDeCompra(impuestos)} vacio={vacioCompra} onCambio={(codigoIvaCompra) => set({ codigoIvaCompra })} />
        </Campo>
        {puedeRecargo && (
          <div className="campo ancho-6 campo-casilla">
            <label className="casilla" htmlFor="ar_sin_recargo">
              <input id="ar_sin_recargo" type="checkbox" checked={form.sinRecargo} onChange={(e) => set({ sinRecargo: e.target.checked })} />
              No lleva recargo de equivalencia
            </label>
          </div>
        )}
      </div>
      {(otraVenta || otraCompra) && (
        <p className="aviso" role="note">
          La familia {familia?.nombre} lleva {[otraVenta && `${nombre(otraVenta)} en ventas`, otraCompra && `${nombre(otraCompra)} en compras`].filter(Boolean).join(" y ")}.{" "}
          <button className="btn small secondary" type="button"
            onClick={() => set({ codigoIva: familia?.efectivos?.codigoIva || form.codigoIva, codigoIvaCompra: familia?.efectivos?.codigoIvaCompra ?? form.codigoIvaCompra })}>
            Usar el IVA de la familia
          </button>
        </p>
      )}
      <h3 className="seccion-ficha">En los documentos</h3>
      <table className="tabla-ficha" aria-label="Impuestos en los documentos">
        <thead>
          <tr><th>Operación</th><th>Impuesto</th><th className="num">Recargo</th></tr>
        </thead>
        <tbody>
          {form.seVende && (
            <>
              <tr><td>Venta a un cliente en régimen general</td><td>{nombre(ivaVenta)}</td><td className="num">—</td></tr>
              {!esIgic(ivaVenta) && (
                <tr>
                  <td>Venta a un minorista en recargo de equivalencia</td>
                  <td>{nombre(ivaVenta)}</td>
                  <td className="num">{recargo > 0 ? `${recargo.toLocaleString("es-ES")}%` : "—"}</td>
                </tr>
              )}
            </>
          )}
          {form.seCompra && (
            <tr><td>Compra a un proveedor en régimen general</td><td>{ivaCompra ? nombre(ivaCompra) : "El del proveedor o el general de la empresa"}</td><td className="num">—</td></tr>
          )}
          <tr><td>Cliente o proveedor en otro régimen</td><td>El de su régimen</td><td className="num">—</td></tr>
        </tbody>
      </table>
    </>
  );
}
