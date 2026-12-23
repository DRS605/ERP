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

/** Pone los mismos datos en muchos artículos a la vez. Enseña antes qué cambia en cada uno. */
export function CambiarDatosArticulos({ alcances, onCerrar, onAplicados }: Props) {
  const campos = useCamposFicha();
  const [alcance, setAlcance] = useState<Alcance>(() => alcancesDe(alcances)[0]?.valor ?? "visibles");
  const [cambios, setCambios] = useState<CambioComun[]>([{ campo: "", valor: "", vacio: false }]);
  const pedido = valoresComunes(cambios, campos ?? []);
  const cuerpo = "valores" in pedido ? { seleccion: seleccionDe(alcances, alcance), valores: pedido.valores } : null;
  const { previo, error } = usePrevioFichas("/productos/modificar", cuerpo);

  async function guardar() {
    if (!cuerpo) throw new Error("motivo" in pedido ? pedido.motivo : "Elige qué dato se cambia.");
    if (error) throw new Error(error);
    if (previo && previo.cambian === 0) throw new Error("Con estos datos no cambia ningún artículo.");
    onAplicados(resumenFichas(await api.post<ResultadoFichas>("/productos/modificar", { ...cuerpo, previsualizar: false }), "cambiar"));
  }

  return (
    <Modal titulo="Cambiar datos de los artículos" ancho={960} onGuardar={guardar} onCerrar={onCerrar} textoGuardar={previo && previo.cambian > 0 ? `Cambiar ${cuantosArticulos(previo.cambian)}` : "Cambiar"}>
      <div className="cabecera-pedido"><QueArticulos alcances={alcances} valor={alcance} onCambio={setAlcance} /></div>
      {campos === null ? <p className="vacio-ficha">Cargando…</p> : <CambiosComunes campos={campos} cambios={cambios} onCambio={setCambios} />}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {cuerpo && !previo && !error && <p className="vacio-ficha">Calculando qué cambia…</p>}
      {previo && <FichasTratadas resultado={previo} />}
    </Modal>
  );
}
