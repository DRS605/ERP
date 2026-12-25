import { useEffect, useState } from "react";
import { conSuSigno, eurosQueSalda, type PlazoPendiente } from "../lib/cobros";
import { eur, fecha as dia } from "../lib/format";
import { esEuro, leerCambio, textoCambio, type CambioDelDia } from "../lib/moneda";
import { redondear } from "../lib/redondeo";
import { Campo } from "./Ficha";

/** Los euros que entran o salen del banco por una factura que no va en euros. Se proponen al cambio de ese día, hasta que se escriban. */
export function useImporteEnBanco({ id, divisa: suya, importe, fecha, plazos, sale }: {
  id: string; divisa?: string;
  /** Lo que se paga en su moneda. */
  importe: string; fecha: string;
  /** Lo que falta de la factura, por orden de vencimiento. */
  plazos: PlazoPendiente[];
  /** Es dinero que sale: un pago o una devolución. */
  sale?: boolean;
}) {
  const euro = esEuro(suya);
  const divisa = suya ?? "";
  const [enBanco, setEnBanco] = useState<string | null>(null);
  const [cambio, setCambio] = useState<CambioDelDia | null | undefined>();
  useEffect(() => {
    if (euro) return;
    let vigente = true;
    setCambio(undefined);
    void leerCambio(divisa, fecha).then((c) => vigente && setCambio(c));
    return () => { vigente = false; };
  }, [euro, divisa, fecha]);
  if (euro) return { cuerpo: () => ({ importe: Number(importe) || 0 }), campo: null };

  const euros = enBanco ?? (cambio && Number(importe) > 0 ? String(redondear(Number(importe) / cambio.porEuro)) : "");
  const salda = eurosQueSalda(plazos, Number(importe) || 0);
  // Cuando el dinero sale, lo que sale de más es lo que se pierde.
  const diferencia = redondear(sale ? salda - Number(euros) : Number(euros) - salda);
  return {
    /** Lo que se manda. Falla si faltan los euros. */
    cuerpo: () => {
      if (!(Number(euros) > 0)) throw new Error(`Indica el importe en euros ${sale ? "salido del" : "entrado en el"} banco.`);
      return { importe: Number(euros), importeDivisa: Number(importe) || 0 };
    },
    campo: (
      <>
        <Campo etiqueta={sale ? "Salida de banco (€)" : "Entrada en banco (€)"} id={id} ancho={2}>
          <input id={id} type="number" step="0.01" min="0" value={euros} onChange={(e) => setEnBanco(e.target.value)} />
        </Campo>
        <div className="campo ancho-4 nota-cobro">
          {enBanco === null && cambio && <p>A {textoCambio(cambio.porEuro, divisa)}{cambio.fecha === fecha ? "" : `, del ${dia(cambio.fecha)}`}. Si el banco ha {sale ? "cargado" : "abonado"} otra cantidad, cámbiala.</p>}
          {enBanco === null && cambio === null && <p>Sin tipo de cambio de {divisa} para esa fecha: indica el importe en euros {sale ? "pagado" : "ingresado"}.</p>}
          {Number(euros) > 0 && salda > 0 && (
            <p>Salda {eur(salda)} de la factura.{diferencia !== 0 && <> Diferencia de cambio: <strong className={diferencia < 0 ? "mal" : undefined}>{conSuSigno(diferencia)}</strong>.</>}</p>
          )}
        </div>
      </>
    ),
  };
}
