import { useState } from "react";
import { api } from "../lib/cliente";
import { alcancesDe, cuantosArticulos, resumenFichas, seleccionDe, valoresComunes, type Alcance, type AlcancesArticulos, type CambioComun, type ResultadoFichas } from "../lib/fichasArticulo";
import { CambiosComunes, QueArticulos, useCamposFicha, usePrevioFichas } from "./CambiosComunes";
import { FichasTratadas } from "./FichasTratadas";
import { Modal } from "./Modal";

interface Props {
  alcances: AlcancesArticulos;
  onCerrar: () => void;
  onAplicados: (mensaje: string) => void;
}

/** Da de alta una copia de cada artículo, cambiando algo de su nombre y los datos que se digan. */
export function CopiarArticulos({ alcances, onCerrar, onAplicados }: Props) {
  const campos = useCamposFicha();
  const [alcance, setAlcance] = useState<Alcance>(() => alcancesDe(alcances)[0]?.valor ?? "visibles");
  const [buscar, setBuscar] = useState("");
  const [por, setPor] = useState("");
  const [cambios, setCambios] = useState<CambioComun[]>([]);
  const pedido = valoresComunes(cambios, campos ?? [], false);
  const cuerpo = "valores" in pedido ? { seleccion: seleccionDe(alcances, alcance), buscar: buscar.trim() || null, por: por.trim() || null, valores: pedido.valores } : null;
  const { previo, error } = usePrevioFichas("/productos/copiar", cuerpo);

  async function guardar() {
    if (!cuerpo) throw new Error("motivo" in pedido ? pedido.motivo : "Elige qué dato se cambia.");
    if (error) throw new Error(error);
    if (previo && previo.nuevos === 0) throw new Error("No se puede copiar ninguno: mira por qué en la lista.");
    onAplicados(resumenFichas(await api.post<ResultadoFichas>("/productos/copiar", { ...cuerpo, previsualizar: false }), "copiar"));
  }

  return (
    <Modal titulo="Copiar artículos" ancho={960} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={previo && previo.nuevos > 0 ? `Dar de alta ${cuantosArticulos(previo.nuevos)}` : "Copiar"}>
      <div className="cabecera-pedido">
        <QueArticulos alcances={alcances} valor={alcance} onCambio={setAlcance} />
        <div>
          <label htmlFor="cp_buscar">Cambiar en el nombre</label>
          <input id="cp_buscar" autoComplete="off" value={buscar} onChange={(e) => setBuscar(e.target.value)} />
        </div>
        <div>
          <label htmlFor="cp_por">Por</label>
          <input id="cp_por" autoComplete="off" value={por} onChange={(e) => setPor(e.target.value)} />
        </div>
      </div>
      <p className="nota-precios">Cada copia toma el siguiente código de su familia. No se copian los códigos de barras, los componentes, los proveedores ni las variantes.</p>
      {campos === null ? <p className="vacio-ficha">Cargando…</p> : <CambiosComunes campos={campos} cambios={cambios} onCambio={setCambios} />}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {cuerpo && !previo && !error && <p className="vacio-ficha">Calculando las copias…</p>}
      {previo && <FichasTratadas resultado={previo} />}
    </Modal>
  );
}
