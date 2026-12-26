import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { esAjustable, importesDeFactura, seAutoliquida, totalEscrito, type FacturaCompra, type FormularioFacturaCompra, type ImportesCompra, type ImpuestoDeFactura } from "../lib/facturasCompra";
import { eur } from "../lib/format";
import { etiquetaImpuesto, type Impuesto } from "../lib/impuestos";
import { useDinero } from "../lib/moneda";
import { redondear } from "../lib/redondeo";
import { EnEuros } from "./CampoDivisa";
import { Campo } from "./Ficha";
import { TotalDocumento } from "./TotalDocumento";

interface ClaveRetencion { codigo: string; nombre: string; modelo: number }

/** Las claves del 190 y del 180 con las que se declara una retención. */
export function useClavesRetencion(activo: boolean) {
  const [claves, setClaves] = useState<ClaveRetencion[]>([]);
  useEffect(() => {
    if (!activo) return;
    let vigente = true;
    api.get<ClaveRetencion[]>("/impuestos/claves-retencion").then((l) => vigente && setClaves(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => { vigente = false; };
  }, [activo]);
  return claves;
}

/** Cómo se llama un impuesto en una compra: el catálogo nombra la operación intracomunitaria como la ve quien vende. */
const nombreDe = ({ codigoIva: codigo, porcentaje, operacion }: ImpuestoDeFactura, impuestos: Impuesto[]) =>
  etiquetaImpuesto({ nombre: operacion === "Intracomunitaria" ? "Adquisición intracomunitaria" : impuestos.find((i) => i.codigo === codigo)?.nombre ?? codigo, porcentaje });

/** Los impuestos y la retención de una factura que se está escribiendo: se cotejan con los que trae el documento, y la cuota se ajusta si difiere en céntimos. */
export function ImpuestosFacturaCompra({ form, poner, prevista, alDia, impuestos, fijo, porcentajeProveedor }: {
  form: FormularioFacturaCompra;
  poner: (cambio: Partial<FormularioFacturaCompra>) => void;
  prevista: FacturaCompra | null;
  alDia: boolean;
  impuestos: Impuesto[];
  /** El recibo o la autofactura ya se ha expedido: sus importes no cambian. */
  fijo?: boolean;
  porcentajeProveedor?: number;
}) {
  const claves = useClavesRetencion(true);
  const { dinero } = useDinero();
  const suma = prevista && importesDeFactura(prevista);
  const total = totalEscrito(form);
  const diferencia = suma && alDia && total !== null ? redondear(total - suma.total) : 0;
  const conRecargo = !!suma && suma.recargo !== 0;
  const conDeducible = !!suma && suma.cuotas.some((c) => c.cuotaEnEuros !== c.deducible);
  const irpf = form.porcentajeIrpf === "" ? porcentajeProveedor ?? 0 : Number(form.porcentajeIrpf);
  const ajustar = (codigo: string, cambio: { cuota?: string; recargo?: string }, antes: { cuota: number; recargo: number }) =>
    poner({ cuotas: { ...form.cuotas, [codigo]: { ...(form.cuotas[codigo] ?? { cuota: String(antes.cuota), ...(conRecargo && { recargo: String(antes.recargo) }) }), ...cambio } } });
  return (
    <>
      {suma && suma.cuotas.length > 0 && (
        <div className="tabla-desplazable">
          <table className={`tabla-ficha tabla-vencimientos${alDia ? "" : " calculando"}`} aria-label="Impuestos de la factura">
            <thead><tr><th>Impuesto</th><th className="num">Base</th><th className="num">Cuota</th>{conRecargo && <th className="num">Recargo</th>}{conDeducible && <th className="num">Deducible (€)</th>}<th /></tr></thead>
            <tbody>
              {suma.cuotas.map((c) => {
                const escrita = form.cuotas[c.codigoIva];
                const ajustable = !fijo && esAjustable(c, suma.cuotas);
                const nombre = nombreDe(c, impuestos);
                return (
                  <tr key={`${c.codigoIva}|${c.porcentaje}`}>
                    <td data-titulo="Impuesto"><div>{nombre}{seAutoliquida(c.operacion) && <span className="dato-menor">Autoliquidado</span>}</div></td>
                    <td data-titulo="Base" className="num">{dinero(c.base)}</td>
                    <td data-titulo="Cuota" className="num">
                      {ajustable ? <input className="num" type="number" step="0.01" aria-label={`Cuota de ${nombre}`} value={escrita?.cuota ?? String(c.cuota)} onChange={(e) => ajustar(c.codigoIva, { cuota: e.target.value }, c)} /> : dinero(c.cuota)}
                    </td>
                    {conRecargo && (
                      <td data-titulo="Recargo" className="num">
                        {ajustable && c.recargo !== 0 ? <input className="num" type="number" step="0.01" aria-label={`Recargo de ${nombre}`} value={escrita?.recargo ?? String(c.recargo)} onChange={(e) => ajustar(c.codigoIva, { recargo: e.target.value }, c)} /> : dinero(c.recargo)}
                      </td>
                    )}
                    {conDeducible && <td data-titulo="Deducible" className="num">{eur(c.deducible)}</td>}
                    <td className="acciones-fila">
                      {escrita && ajustable && <button type="button" className="btn small terciario" aria-label={`Calcular la cuota de ${nombre}`} onClick={() => poner({ cuotas: Object.fromEntries(Object.entries(form.cuotas).filter(([codigo]) => codigo !== c.codigoIva)) })}>Calcular</button>}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <div className="rejilla">
        <Campo etiqueta="Retención de IRPF, %" id="fcp_irpf"><input id="fcp_irpf" type="number" min="0" max="100" step="any" disabled={fijo} value={form.porcentajeIrpf === "" ? String(porcentajeProveedor ?? 0) : form.porcentajeIrpf} onChange={(e) => poner({ porcentajeIrpf: e.target.value })} /></Campo>
        {irpf > 0 && (
          <Campo etiqueta="Clave de retención" id="fcp_clave">
            <select id="fcp_clave" value={form.claveRetencion} onChange={(e) => poner({ claveRetencion: e.target.value })}>
              <option value="">Según proveedor</option>
              {claves.map((c) => <option key={c.codigo} value={c.codigo}>{c.nombre}</option>)}
              {form.claveRetencion && !claves.some((c) => c.codigo === form.claveRetencion) && <option value={form.claveRetencion}>{form.claveRetencion}</option>}
            </select>
          </Campo>
        )}
        {!fijo && <Campo etiqueta="Total de la factura" id="fcp_total" error={diferencia !== 0 ? `Diferencia de ${dinero(diferencia)} con el total calculado.` : undefined}><input id="fcp_total" type="number" step="0.01" value={form.totalFactura} onChange={(e) => poner({ totalFactura: e.target.value })} /></Campo>}
      </div>
      {prevista && suma && <TotalesFacturaCompra factura={prevista} importes={suma} impuestos={impuestos} alDia={alDia} />}
    </>
  );
}

/** Lo que suma una factura de compra. */
export function TotalesFacturaCompra({ factura: f, importes: x = importesDeFactura(f), impuestos, alDia = true }: { factura: FacturaCompra; importes?: ImportesCompra; impuestos: Impuesto[]; alDia?: boolean }) {
  const { dinero } = useDinero();
  const cobradas = x.cuotas.filter((c) => !seAutoliquida(c.operacion) && c.cuota !== 0);
  return (
    <div className={`totales-documento${alDia ? "" : " calculando"}`}>
      {(cobradas.length > 0 || x.suplidos !== 0 || x.retencion !== 0) && <TotalDocumento etiqueta="Base imponible" valor={dinero(x.base)} />}
      {cobradas.map((c) => <TotalDocumento key={`${c.codigoIva}|${c.porcentaje}`} etiqueta={nombreDe(c, impuestos)} valor={dinero(c.cuota)} />)}
      {x.recargo !== 0 && <TotalDocumento etiqueta="Recargo de equivalencia" valor={dinero(x.recargo)} />}
      {x.retencion !== 0 && <TotalDocumento etiqueta={`Retención de IRPF ${f.porcentajeIrpf.toLocaleString("es-ES")} %`} valor={dinero(-x.retencion)} />}
      {x.suplidos !== 0 && <TotalDocumento etiqueta="Suplidos" valor={dinero(x.suplidos)} />}
      <TotalDocumento etiqueta="Total" valor={dinero(x.total)} fuerte />
      <EnEuros total={x.total} enEuros={x.enEuros} />
      {x.sustituido !== 0 && (
        <>
          <TotalDocumento etiqueta={(f.rectificacion?.facturas.length ?? 0) > 1 ? "Facturas sustituidas" : "Factura sustituida"} valor={dinero(-x.sustituido)} />
          <TotalDocumento etiqueta="Diferencia" valor={dinero(redondear(x.total - x.sustituido))} fuerte />
        </>
      )}
    </div>
  );
}

/** Los impuestos de una factura que no se está corrigiendo, si dicen algo más que sus totales. */
export function ImpuestosLeidos({ factura: f, impuestos }: { factura: FacturaCompra; impuestos: Impuesto[] }) {
  const { dinero } = useDinero();
  const { cuotas, recargo } = importesDeFactura(f);
  if (cuotas.length < 2 && !cuotas.some((c) => seAutoliquida(c.operacion)) && cuotas.every((c) => c.cuotaEnEuros === c.deducible)) return null;
  return (
    <>
      <h3 className="seccion-ficha">Impuestos</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Impuestos de la factura">
          <thead><tr><th>Impuesto</th><th className="num">Base</th><th className="num">Cuota</th>{recargo !== 0 && <th className="num">Recargo</th>}<th className="num">Deducible (€)</th></tr></thead>
          <tbody>
            {cuotas.map((c) => (
              <tr key={`${c.codigoIva}|${c.porcentaje}`}>
                <td data-titulo="Impuesto"><div>{nombreDe(c, impuestos)}{seAutoliquida(c.operacion) && <span className="dato-menor">Autoliquidado</span>}</div></td>
                <td data-titulo="Base" className="num">{dinero(c.base)}</td><td data-titulo="Cuota" className="num">{dinero(c.cuota)}</td>{recargo !== 0 && <td data-titulo="Recargo" className="num">{dinero(c.recargo)}</td>}
                <td data-titulo="Deducible" className="num">{eur(c.deducible)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
