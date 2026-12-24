import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import type { FacturaEnLista, ListaFacturas } from "../lib/facturas";
import { fecha } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";

interface Props {
  clienteId: string;
  divisa: string;
  /** Las que ya están puestas. */
  puestas: string[];
  onElegir: (ids: string[]) => void;
  onCerrar: () => void;
}

/** Más facturas del mismo cliente para corregirlas con la misma rectificativa: un descuento por lo que ha comprado, por ejemplo. */
export function ElegirFacturas({ clienteId, divisa, puestas, onElegir, onCerrar }: Props) {
  const [texto, setTexto] = useState("");
  const [lista, setLista] = useState<ListaFacturas | null>(null);
  const [error, setError] = useState("");
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const { dinero } = dineroEn(divisa);
  useEffect(() => {
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<ListaFacturas>(`/facturas/lista${consultaDe({ clienteId, texto })}`)
        .then((l) => { if (vigente) { setLista({ facturas: l?.facturas ?? [], hayMas: !!l?.hayMas }); setError(""); } })
        .catch((e: Error) => vigente && setError(e.message));
    }, texto ? 250 : 0);
    return () => { vigente = false; clearTimeout(espera); };
  }, [clienteId, texto]);
  // Un abono no se corrige: se corrige la factura de la que sale. Y todas tienen que ir en la misma moneda.
  const sirven = (lista?.facturas ?? []).filter((f) => f.tipo !== "Simplificada" && f.situacion !== "Anulada" && f.situacion !== "Rectificada" && f.recuperaIva == null && f.total > 0 && (f.divisa ?? "EUR") === divisa && !puestas.includes(f.id));
  const marcar = (claves: string[], si: boolean) => setElegidas((antes) => marcarFilas(antes, claves, si));
  const suya = (f: FacturaEnLista) => dinero(f.totalDivisa ?? f.total);

  return (
    <Modal titulo="Corregir también otras facturas" ancho={640} textoGuardar={elegidas.size > 1 ? `Añadir ${elegidas.size} facturas` : "Añadir"} onCerrar={onCerrar}
      onGuardar={() => { if (elegidas.size === 0) throw new Error("Elige alguna factura."); onElegir([...elegidas]); }}>
      <div className="acciones-lista filtros-lista"><input className="buscador" type="search" autoFocus aria-label="Buscar facturas del cliente" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} /></div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && sirven.length === 0 && <p className="vacio-ficha">{texto ? "Ninguna coincide con la búsqueda." : "No tiene otras facturas que se puedan corregir."}</p>}
      {sirven.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Facturas del cliente">
            <thead><tr><th><MarcaFilas claves={sirven.map((f) => f.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Elegir todas" /></th><th>Factura</th><th>Emisión</th><th className="num">Total</th></tr></thead>
            <tbody>
              {sirven.map((f) => (
                <tr key={f.id}>
                  <td><MarcaFilas claves={[f.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Elegir ${f.numeroCompleto}`} /></td>
                  <td data-titulo="Factura"><strong className="mono">{f.numeroCompleto}</strong>{!!f.corregidaPor?.length && <span className="dato-menor">Corregida por {f.corregidaPor.join(", ")}</span>}</td>
                  <td data-titulo="Emisión">{fecha(f.fechaEmision)}</td>
                  <td data-titulo="Total" className="num">{suya(f)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {lista?.hayMas && <p className="nota-totales" role="note">Hay más: busca la que falte por su número.</p>}
    </Modal>
  );
}
