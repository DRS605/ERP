import { useState } from "react";
import { hoyIso } from "../lib/cartasPorte";
import { articulos, articulosQueCambian, CAMPOS_VENTA, type LecturaTarifa } from "../lib/preciosCompra";
import { CampoFichero, ColumnasTarifa, FilasTarifa, useFicheroPrecios, type FicheroPrecios } from "./LecturaTarifa";
import { Modal } from "./Modal";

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
    onAplicados(`Precios puestos en ${articulos(r ? articulosQueCambian(r) : 0)}.`);
  }

  return (
    <Modal titulo="Importar precios" ancho={1000} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={cambian > 0 ? `Poner precio a ${articulos(cambian)}` : "Poner precios"}>
      <div className="cabecera-pedido">
        <CampoFichero id="iv_fichero" onElegir={(f) => void elegir(f)} />
        <div>
          <label htmlFor="iv_desde">Desde</label>
          <input id="iv_desde" type="date" value={desde} onChange={(e) => setDesde(e.target.value)} />
        </div>
        <div>
          <label htmlFor="iv_hasta" title="Con fecha de fin es una oferta: al acabar vuelven los de antes">Hasta</label>
          <input id="iv_hasta" type="date" value={hasta} min={desde} onChange={(e) => setHasta(e.target.value)} />
        </div>
      </div>
      <div className="opciones-tarifa">
        <label className="casilla">
          <input type="checkbox" checked={anadirNuevos} onChange={(e) => setAnadirNuevos(e.target.checked)} />
          Poner precio también a los artículos que no lo tienen
        </label>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {leyendo && !lectura && <p className="vacio-ficha">Leyendo el fichero…</p>}
      {!lectura && !leyendo && !error && <p className="nota-precios">Hacen falta el código del artículo o su código de barras, y el precio. Varias filas del mismo artículo con distinta cantidad son sus precios por cantidad.</p>}
      {lectura && (
        <div aria-busy={leyendo}>
          <ColumnasTarifa lectura={lectura} campos={CAMPOS_VENTA} onPoner={ponerColumna} />
          {lectura.tarifa && <FilasTarifa tarifa={lectura.tarifa} pedido={desde} noVienen={`Tienen precio en ${donde} y no están en el fichero. Se quedan como están.`} />}
        </div>
      )}
    </Modal>
  );
}
