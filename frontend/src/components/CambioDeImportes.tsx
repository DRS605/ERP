import type { ImportesFactura } from "../lib/facturas";
import { useDinero } from "../lib/moneda";

const TITULOS = ["Actual", "Resultado", "Diferencia"];

/** Lo que suman las facturas hoy, lo que sumarán y lo que cambia. */
export function CambioDeImportes({ antes, despues, diferencia, calculando }: { antes: ImportesFactura; despues: ImportesFactura; diferencia: ImportesFactura; calculando?: boolean }) {
  const { dinero } = useDinero();
  const filas: { nombre: string; de: (i: ImportesFactura) => number; siempre?: boolean }[] = [
    { nombre: "Base imponible", de: (i) => i.base, siempre: true }, { nombre: "Impuestos", de: (i) => i.iva, siempre: true }, { nombre: "Recargo de equivalencia", de: (i) => i.recargo },
    { nombre: "Retención de IRPF", de: (i) => -i.retencion }, { nombre: "Suplidos", de: (i) => i.suplidos ?? 0 },
  ];
  const tres = [antes, despues, diferencia];
  return (
    <table className={`tabla-ficha cambio-importes${calculando ? " calculando" : ""}`} aria-label="Cambios">
      <thead><tr><th aria-label="Importe" />{TITULOS.map((t) => <th key={t} className="num">{t}</th>)}</tr></thead>
      <tbody>
        {filas.filter((f) => f.siempre || tres.some((i) => f.de(i) !== 0)).map((f) => <tr key={f.nombre}><th scope="row">{f.nombre}</th>{tres.map((i, n) => <td key={n} className="num" data-titulo={TITULOS[n]}>{dinero(f.de(i))}</td>)}</tr>)}
        <tr className="fila-total"><th scope="row">Total</th>{tres.map((i, n) => <td key={n} className="num" data-titulo={TITULOS[n]}>{dinero(i.total)}</td>)}</tr>
      </tbody>
    </table>
  );
}
