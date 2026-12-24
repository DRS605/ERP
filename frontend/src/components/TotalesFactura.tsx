import type { ReactNode } from "react";
import { nombreSuplido } from "../lib/cargosVenta";
import type { ImpuestoFactura, SuplidoFactura } from "../lib/facturas";
import { cantidad } from "../lib/format";
import { useDinero } from "../lib/moneda";
import { TotalDocumento } from "./TotalDocumento";

interface Props {
  base: number;
  /** Uno por tipo. Sin ellos (facturas antiguas), todo el impuesto junto con el nombre que se diga. */
  impuestos: ImpuestoFactura[] | undefined;
  cuota: number;
  nombre?: string;
  recargo: number;
  porcentajeIrpf: number;
  retencion: number;
  /** Lo pagado por cuenta del cliente. */
  suplidos?: SuplidoFactura[];
  total: number;
  /** Se está calculando de nuevo: lo que se ve es de antes. */
  calculando?: boolean;
  /** Lo que va delante de la base. */
  children?: ReactNode;
}

/** Lo que suma una factura: su base, el IVA o el IGIC de cada tipo, el recargo, la retención y los suplidos. */
export function TotalesFactura({ base, impuestos: tipos = [], cuota, nombre = "IVA", recargo, porcentajeIrpf, retencion, suplidos, total, calculando, children }: Props) {
  const { dinero } = useDinero();
  const deUno = (i: ImpuestoFactura) => `${i.esIgic ? "IGIC" : "IVA"} ${cantidad(i.porcentajeIva)} %${tipos.length > 1 ? ` de ${dinero(i.base)}` : ""}`;
  return (
    <div className={`totales-documento${calculando ? " calculando" : ""}`}>
      {children}
      <TotalDocumento etiqueta="Base imponible" valor={dinero(base)} />
      {tipos.length > 0 ? tipos.map((i) => <TotalDocumento key={`${i.porcentajeIva}${i.esIgic}`} etiqueta={deUno(i)} valor={dinero(i.cuotaIva)} />) : <TotalDocumento etiqueta={nombre} valor={dinero(cuota)} />}
      {!!recargo && <TotalDocumento etiqueta="Recargo de equivalencia" valor={dinero(recargo)} />}
      {!!retencion && <TotalDocumento etiqueta={`Retención IRPF${porcentajeIrpf ? ` ${cantidad(porcentajeIrpf)} %` : ""}`} valor={dinero(-retencion)} />}
      {suplidos?.map((s, i) => <TotalDocumento key={s.id ?? i} etiqueta={nombreSuplido(s)} valor={dinero(s.importe)} />)}
      <TotalDocumento etiqueta="Total" valor={dinero(total)} fuerte />
    </div>
  );
}
