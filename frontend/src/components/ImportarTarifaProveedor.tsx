import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { articulos, articulosQueCambian, type LecturaTarifa } from "../lib/preciosCompra";
import { CampoFichero, ColumnasTarifa, FilasTarifa, useFicheroPrecios } from "./LecturaTarifa";
import { Modal } from "./Modal";
import { hoyIso } from "../lib/hoy";

interface Props {
  proveedores: { id: string; nombre: string }[];
  /** El proveedor ya elegido. */
  proveedorId?: string;
  onCerrar: () => void;
  onAplicada: (mensaje: string, proveedorId: string) => void;
}

/** Lee la tarifa de un proveedor en Excel o CSV: reconoce sus columnas, enseña qué cambia en cada artículo y, al confirmar, pone los precios. */
export function ImportarTarifaProveedor({ proveedores, proveedorId = "", onCerrar, onAplicada }: Props) {
  const [proveedor, setProveedor] = useState(proveedorId);
  const [desde, setDesde] = useState(hoyIso());
  const [hasta, setHasta] = useState("");
  const [divisa, setDivisa] = useState("");
  const [divisas, setDivisas] = useState<{ codigo: string; nombre: string }[]>([]);
  const [anadirNuevos, setAnadirNuevos] = useState(true);
  const [costeFicha, setCosteFicha] = useState(true);

  useEffect(() => {
    api.get<{ codigo: string; nombre: string }[]>("/divisas").then((l) => setDivisas(Array.isArray(l) ? l : [])).catch(() => setDivisas([]));
  }, []);

  const opciones = { proveedorId: proveedor, desde: desde || null, hasta: hasta || null, divisa: divisa || null, anadirNuevos, costeFicha: costeFicha && !hasta };
  const { lectura, leyendo, error, cambian, elegir, ponerColumna, aplicar } = useFicheroPrecios((f) => api.post<LecturaTarifa>("/precios-compra/importar", { ...opciones, ...f }), opciones,
    proveedor ? "" : "Selecciona el proveedor.");

  async function guardar() {
    const r = await aplicar();
    const hechos = r ? articulosQueCambian(r) : 0;
    onAplicada(`Tarifa aplicada a ${articulos(hechos)}.${r && r.costesFicha > 0 ? ` Coste de la ficha cambiado en ${articulos(r.costesFicha)}.` : ""}`, proveedor);
  }

  return (
    <Modal titulo="Importar tarifa de proveedor" ancho={1000} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={cambian > 0 ? `Aplicar a ${articulos(cambian)}` : "Aplicar tarifa"}>
      <div className="cabecera-pedido">
        <div className="ancha">
          <label htmlFor="it_proveedor">Proveedor</label>
          <select id="it_proveedor" value={proveedor} onChange={(e) => setProveedor(e.target.value)}>
            <option value="">Seleccionar</option>
            {proveedores.map((p) => <option key={p.id} value={p.id}>{p.nombre}</option>)}
          </select>
        </div>
        <CampoFichero id="it_fichero" onElegir={(f) => void elegir(f)} />
        <div>
          <label htmlFor="it_desde">Desde</label>
          <input id="it_desde" type="date" value={desde} onChange={(e) => setDesde(e.target.value)} />
        </div>
        <div>
          <label htmlFor="it_hasta" title="Con fecha de fin es una oferta: al finalizar se aplica de nuevo la tarifa">Hasta</label>
          <input id="it_hasta" type="date" value={hasta} min={desde} onChange={(e) => setHasta(e.target.value)} />
        </div>
        <div className="ancha">
          <label htmlFor="it_divisa">Divisa de los precios</label>
          <select id="it_divisa" value={divisa} onChange={(e) => setDivisa(e.target.value)}>
            <option value="">Según artículo y proveedor</option>
            {divisas.map((d) => <option key={d.codigo} value={d.codigo}>{d.codigo} · {d.nombre}</option>)}
          </select>
        </div>
      </div>
      <div className="opciones-tarifa">
        <label className="casilla">
          <input type="checkbox" checked={anadirNuevos} onChange={(e) => setAnadirNuevos(e.target.checked)} />
          Añadir el proveedor a los artículos que no lo tienen
        </label>
        {!hasta && (
          <label className="casilla">
            <input type="checkbox" checked={costeFicha} onChange={(e) => setCosteFicha(e.target.checked)} />
            Actualizar el precio de compra de la ficha si es el proveedor habitual
          </label>
        )}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {leyendo && !lectura && <p className="vacio-ficha">Leyendo la tarifa…</p>}
      {lectura && (
        <div aria-busy={leyendo}>
          <ColumnasTarifa lectura={lectura} onPoner={ponerColumna} />
          {lectura.tarifa && <FilasTarifa tarifa={lectura.tarifa} pedido={desde} conReferencia noVienen="Artículos comprados al proveedor que no figuran en su tarifa. Conservan el precio anterior." />}
        </div>
      )}
    </Modal>
  );
}
