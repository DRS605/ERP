import { useState } from "react";
import { alcancesDe, porGrupo, seleccionDe, type Alcance, type AlcancesArticulos } from "../lib/fichasArticulo";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { QueArticulos, useCamposFicha } from "./CambiosComunes";
import { Modal } from "./Modal";

/** Los artículos en un Excel con todos sus datos, o los de unos grupos. El mismo fichero se puede cambiar y volver a importar. */
export function ExportarArticulos({ alcances, onCerrar }: { alcances: AlcancesArticulos; onCerrar: () => void }) {
  const campos = useCamposFicha();
  const grupos = porGrupo((campos ?? []).filter((c) => c.exportable));
  const [alcance, setAlcance] = useState<Alcance>(() => alcancesDe(alcances)[0]?.valor ?? "visibles");
  const [sin, setSin] = useState<Set<string>>(new Set());

  async function exportar() {
    const elegidos = grupos.map((g) => g.grupo).filter((g) => !sin.has(g));
    if (elegidos.length === 0) throw new Error("Selecciona al menos un grupo de datos.");
    await descargarListado("/productos/exportar", `Artículos ${hoyIso()}.xlsx`, { seleccion: seleccionDe(alcances, alcance), grupos: sin.size === 0 ? null : elegidos });
    onCerrar();
  }

  return (
    <Modal titulo="Exportar fichas a Excel" ancho={620} onGuardar={exportar} onCerrar={onCerrar} textoGuardar="Exportar">
      <div className="cabecera-pedido"><QueArticulos alcances={alcances} valor={alcance} onCambio={setAlcance} /></div>
      <h3 className="seccion-ficha">Datos a exportar</h3>
      {campos === null ? <p className="vacio-ficha">Cargando…</p> : (
        <div className="opciones-tarifa grupos-datos">
          {grupos.map((g) => (
            <label className="casilla" key={g.grupo}>
              <input type="checkbox" checked={!sin.has(g.grupo)} onChange={(e) => setSin((antes) => {
                const ahora = new Set(antes);
                if (e.target.checked) ahora.delete(g.grupo);
                else ahora.add(g.grupo);
                return ahora;
              })} />
              {g.grupo}
            </label>
          ))}
        </div>
      )}
      <p className="nota-precios">El código y el nombre se incluyen siempre. El fichero se puede modificar y volver a cargar en «Importar».</p>
    </Modal>
  );
}
