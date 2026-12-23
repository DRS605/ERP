import type { ReactNode } from "react";
import type { ImpuestoFactura } from "../lib/facturas";
import { cantidad, eur } from "../lib/format";
import { TotalDocumento } from "./EditorLineasVenta";

interface Props {
  base: number;
  /** Uno por tipo. Sin ellos (facturas antiguas), todo el impuesto junto con el nombre que se diga. */
  impuestos: ImpuestoFactura[] | undefined;
  cuota: number;
  nombre?: string;
  recargo: number;
  porcentajeIrpf: number;
  retencion: number;
  total: number;
  /** Se está calculando de nuevo: lo que se ve es de antes. */
  calculando?: boolean;
  /** Lo que va delante de la base. */
  children?: ReactNode;
}

/** Lo que suma una factura: su base, el IVA o el IGIC de cada tipo, el recargo y la retención. */
export function TotalesFactura({ base, impuestos: tipos = [], cuota, nombre = "IVA", recargo, porcentajeIrpf, retencion, total, calculando, children }: Props) {
  const deUno = (i: ImpuestoFactura) => `${i.esIgic ? "IGIC" : "IVA"} ${cantidad(i.porcentajeIva)} %${tipos.length > 1 ? ` de ${eur(i.base)}` : ""}`;
  return (
    <div className={`totales-documento${calculando ? " calculando" : ""}`}>
      {children}
      <TotalDocumento etiqueta="Base imponible" valor={eur(base)} />
      {tipos.length > 0 ? tipos.map((i) => <TotalDocumento key={`${i.porcentajeIva}${i.esIgic}`} etiqueta={deUno(i)} valor={eur(i.cuotaIva)} />) : <TotalDocumento etiqueta={nombre} valor={eur(cuota)} />}
      {!!recargo && <TotalDocumento etiqueta="Recargo de equivalencia" valor={eur(recargo)} />}
      {!!retencion && <TotalDocumento etiqueta={`Retención IRPF ${cantidad(porcentajeIrpf)} %`} valor={`−${eur(retencion)}`} />}
      <TotalDocumento etiqueta="Total" valor={eur(total)} fuerte />
    </div>
  );
}
