import type { FacturaNuevaPrevista } from "../lib/facturaNueva";
import { useDinero } from "../lib/moneda";
import { EnEuros } from "./CampoDivisa";
import { TotalDocumento } from "./TotalDocumento";
import { TotalesFactura } from "./TotalesFactura";

/** Lo que sumaría una factura que se está escribiendo, como lo calcula el servidor. */
export function TotalesPrevistos({ previa: p, alDia, error }: { previa: FacturaNuevaPrevista | null | undefined; alDia: boolean; error: string }) {
  const { dinero } = useDinero();
  // Lo de una línea se suma con ella.
  const [enLineas, alPie] = [p?.anadidas.filter((a) => a.deLinea) ?? [], p?.anadidas.filter((a) => !a.deLinea) ?? []];
  if (!p) return error ? null : <p className="nota-totales" role="status">Los importes se calculan al indicar cantidad y precio.</p>;
  return (
    <>
      <TotalesFactura base={p.base} impuestos={p.impuestos} cuota={p.iva} recargo={p.recargo} porcentajeIrpf={p.porcentajeIrpf} retencion={p.retencion} suplidos={p.suplidos} total={p.total} calculando={!alDia}>
        {alPie.length > 0 && <TotalDocumento etiqueta="Suma de las líneas" valor={dinero(enLineas.reduce((suma, a) => suma + a.base, p.netoLineas))} />}
        {alPie.map((a, i) => <TotalDocumento key={i} etiqueta={a.descripcion} valor={dinero(a.base)} />)}
      </TotalesFactura>
      <EnEuros total={p.total} enEuros={p.enEuros?.total} />
      {p.mencionFiscal && <p className="mencion-documento">{p.mencionFiscal}</p>}
    </>
  );
}
