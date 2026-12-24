import { useState } from "react";
import { articulos, articulosQueCambian, CAMPOS_VENTA, type LecturaTarifa } from "../lib/preciosCompra";
import { CampoFichero, ColumnasTarifa, FilasTarifa, useFicheroPrecios, type FicheroPrecios } from "./LecturaTarifa";
import { Modal } from "./Modal";
import { hoyIso } from "../lib/hoy";

export interface FicheroPreciosVenta extends FicheroPrecios { desde: string | null; hasta: string | null; anadirNuevos: boolean }

interface Props {
  /** Dónde se ponen: «la tarifa», «sus precios especiales». */
  donde: string;
  /** Manda el fichero; con `previsualizar` solo dice qué cambia. */
  leer: (f: FicheroPreciosVenta) => Promise<LecturaTarifa>;
  onCerrar: () => void;
  onAplicados: (mensaje: string) => void;
}

/** Pone los precios de una tarifa, o los especiales de un cliente, leídos de un Excel o un CSV. Enseña antes qué cambia. */
export function ImportarPreciosVenta({ donde, leer, onCerrar, onAplicados }: Props) {
  const [desde, setDesde] = useState(hoyIso());
  const [hasta, setHasta] = useState("");
  const [anadirNuevos, setAnadirNuevos] = useState(true);
  const opciones = { desde: desde || null, hasta: hasta || null, anadirNuevos };
  const { lectura, leyendo, error, cambian, elegir, ponerColumna, aplicar } = useFicheroPrecios((f) => leer({ ...opciones, ...f }), opciones);

  async function guardar() {
    const r = await aplicar();
    onAplicados(`Precios asignados en ${articulos(r ? articulosQueCambian(r) : 0)}.`);
  }

  return (
    <Modal titulo="Importar precios" ancho={1000} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={cambian > 0 ? `Asignar precio a ${articulos(cambian)}` : "Asignar precios"}>
      <div className="cabecera-pedido">
        <CampoFichero id="iv_fichero" onElegir={(f) => void elegir(f)} />
        <div>
          <label htmlFor="iv_desde">Desde</label>
          <input id="iv_desde" type="date" value={desde} onChange={(e) => setDesde(e.target.value)} />
        </div>
        <div>
          <label htmlFor="iv_hasta" title="Con fecha de fin es una oferta: al finalizar se aplican de nuevo los precios anteriores">Hasta</label>
          <input id="iv_hasta" type="date" value={hasta} min={desde} onChange={(e) => setHasta(e.target.value)} />
        </div>
      </div>
      <div className="opciones-tarifa">
        <label className="casilla">
          <input type="checkbox" checked={anadirNuevos} onChange={(e) => setAnadirNuevos(e.target.checked)} />
          Incluir artículos sin precio en la tarifa
        </label>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {leyendo && !lectura && <p className="vacio-ficha">Leyendo el fichero…</p>}
      {!lectura && !leyendo && !error && <p className="nota-precios">Columnas necesarias: código del artículo o código de barras, y precio. Varias filas del mismo artículo con distinta cantidad son precios por cantidad.</p>}
      {lectura && (
        <div aria-busy={leyendo}>
          <ColumnasTarifa lectura={lectura} campos={CAMPOS_VENTA} onPoner={ponerColumna} />
          {lectura.tarifa && <FilasTarifa tarifa={lectura.tarifa} pedido={desde} noVienen={`Con precio en ${donde} y ausentes del fichero. No cambian.`} />}
        </div>
      )}
    </Modal>
  );
}
