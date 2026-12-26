import { useMemo } from "react";
import { eur, fecha } from "../lib/format";
import { claveLinea, estaLibre, nombreMedio, rutaDeDocumento, type LineaCartera, type SentidoCartera } from "../lib/operaciones";
import { EnSuMoneda } from "./CampoDivisa";
import { DataTable, useTabla, type Columna } from "./DataTable";
import { Enlace } from "./Enlace";
import { MarcaFilas } from "./MarcaFilas";

const situacion = (l: LineaCartera) => (l.pendiente < 0 && !l.efecto ? "Saldo a favor" : l.efecto ? "Documentado" : l.descontado ? "Descontado" : l.remesa !== null ? "En remesa" : l.devoluciones ? "Devuelto" : l.diasVencido > 0 ? "Vencido" : "Al día");
interface Props {
  sentido: SentidoCartera;
  lineas: LineaCartera[];
  elegidos: Set<string>;
  /** Sin ella no se seleccionan. */
  onMarcar?: (claves: string[], marcado: boolean) => void;
  /** Al pulsar una línea. */
  onFila?: (l: LineaCartera) => void;
  exportarComo?: string;
  vacio?: string;
}

/** Los vencimientos pendientes de cobro o de pago, para seleccionar los que se saldan. */
export function TablaCartera({ sentido, lineas, elegidos, onMarcar, onFila, exportarComo, vacio = "Sin vencimientos pendientes." }: Props) {
  const columnas = useMemo<Columna<LineaCartera>[]>(() => {
    const compra = sentido === "Pago";
    const claves = (filas: LineaCartera[]) => filas.filter(estaLibre).map(claveLinea);
    const plazo = (l: LineaCartera) => (l.plazos > 1 ? `${l.vencimiento}/${l.plazos}` : "");
    return [
      ...(!onMarcar ? [] : [{
        clave: "marca", titulo: "", cabecera: (v: LineaCartera[]) => <MarcaFilas claves={claves(v)} elegidos={elegidos} onMarcar={onMarcar} etiqueta="Seleccionar todos" />,
        render: (l: LineaCartera) => estaLibre(l) && <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[claveLinea(l)]} elegidos={elegidos} onMarcar={onMarcar} etiqueta={`Seleccionar ${l.numero}${l.plazos > 1 ? `, plazo ${l.vencimiento}` : ""}`} /></span>,
      }]),
      { clave: "vence", titulo: "Vencimiento", valor: (l) => l.vence, render: (l) => fecha(l.vence) },
      {
        clave: "documento", titulo: "Documento", valor: (l) => l.numero,
        render: (l) => {
          const ruta = rutaDeDocumento(l);
          return (
            <>
              {ruta ? <Enlace a={ruta} className="mono entero">{l.numero}</Enlace> : <span className="mono entero">{l.numero}</span>}
              {l.concepto && <span className="dato-menor una-linea">{l.concepto}</span>}
            </>
          );
        },
      },
      ...(compra ? [{ clave: "registro", titulo: "Registro", soloExportar: true, valor: (l: LineaCartera) => l.registro ?? "", render: () => null }] : []),
      { clave: "emision", titulo: "Emisión", soloExportar: true, valor: (l) => l.emision, render: () => null },
      { clave: "tercero", titulo: compra ? "Proveedor" : "Cliente", minimo: 170, valor: (l) => l.tercero, render: (l) => l.tercero },
      { clave: "plazo", titulo: "Plazo", valor: plazo, render: plazo },
      { clave: "forma", titulo: "Forma de pago", filtro: "opciones", valor: (l) => l.formaPago ?? nombreMedio(l.medio), render: (l) => l.formaPago ?? nombreMedio(l.medio) },
      {
        clave: "situacion", titulo: "Situación", filtro: "opciones", valor: situacion,
        render: (l) => (
          <>
            <span className={`pill entero ${l.pendiente < 0 || l.descontado || l.efecto ? "info" : l.remesa !== null ? "warn" : l.diasVencido > 0 || l.devoluciones ? "err" : "ok"}`}>
              {situacion(l)}{l.pendiente > 0 && !l.efecto && (l.descontado || (l.remesa === null && l.devoluciones) ? "" : l.remesa !== null ? ` ${l.remesa}` : l.diasVencido > 0 ? ` ${l.diasVencido} d` : "")}
            </span>
            {l.efecto && <span className="dato-menor">{l.efecto.nombre}{l.diasVencido > 0 && `, vencido ${l.diasVencido} d`}</span>}
            {l.descontado && l.remesa !== null && <span className="dato-menor">Remesa {l.remesa}</span>}
            {l.pendiente > 0 && !l.efecto && !!l.devoluciones && l.devuelto && (
              <span className="dato-menor">{l.devoluciones > 1 ? `${l.devoluciones} devoluciones, la última el ${fecha(l.devuelto)}` : fecha(l.devuelto)}{l.motivoDevolucion && ` · ${l.motivoDevolucion}`}</span>
            )}
          </>
        ),
      },
      { clave: "importe", titulo: "Importe", numerica: true, soloExportar: true, valor: (l) => l.importe, render: () => null },
      {
        clave: "pendiente", titulo: "Pendiente", numerica: true, valor: (l) => l.pendiente, suma: (t) => eur(t),
        render: (l) => <><strong className={l.pendiente < 0 ? "bien" : undefined}>{eur(l.pendiente)}</strong><EnSuMoneda divisa={l.divisa} importe={l.pendienteDivisa} /></>,
      },
    ];
  }, [sentido, elegidos, onMarcar]);
  const tabla = useTabla(columnas, lineas);
  return (
    <div className="tarjeta-lista">
      <DataTable tabla={tabla} nombres={["vencimiento", "vencimientos"]} exportarComo={exportarComo} claveFila={claveLinea} onFila={onFila} vacio={vacio} />
    </div>
  );
}
