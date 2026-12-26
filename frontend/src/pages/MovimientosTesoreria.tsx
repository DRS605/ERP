import { useState } from "react";
import { NuevoMovimiento, NuevoTraspaso } from "../components/DialogosTesoreria";
import { FichaEnPagina } from "../components/Ficha";
import { ListaDeOperaciones, useOperaciones } from "../components/ListaDeOperaciones";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { useToast } from "../lib/toast";
import { gestiona, type Operacion } from "../lib/operaciones";
import { FichaOperacion } from "./FichaOperacion";

/** Todo lo que ha entrado y salido de las cuentas y las cajas: cobros, pagos, traspasos y movimientos directos. */
export function MovimientosTesoreria() {
  const toast = useToast();
  const [dialogo, setDialogo] = useState<"traspaso" | "movimiento" | null>(null);
  const operaciones = useOperaciones(true, null);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(operaciones.operaciones, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  const hecho = (o: Operacion) => { setDialogo(null); toast(`${o.numero} registrado.`, "ok"); operaciones.cargar(); abrir({ id: o.id }); };
  return (
    <>
      <RutaFicha base="/movimientos-tesoreria" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(operaciones.tabla.visibles)}>
          <FichaOperacion key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={operaciones.cargar} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Movimientos de tesorería</h1>
            {gestiona("Traspaso") && (
              <div className="acciones-lista">
                <button type="button" className="btn small secondary" onClick={() => setDialogo("movimiento")}>+ Movimiento directo</button>
                <button type="button" className="btn small" onClick={() => setDialogo("traspaso")}>+ Traspaso</button>
              </div>
            )}
          </div>
          <ListaDeOperaciones operaciones={operaciones} nombres={["movimiento", "movimientos"]} exportarComo="movimientos-tesoreria" conTipo onAbrir={(o) => abrir({ id: o.id })} />
        </div>
      )}
      {dialogo === "traspaso" && <NuevoTraspaso onCerrar={() => setDialogo(null)} onHecho={hecho} />}
      {dialogo === "movimiento" && <NuevoMovimiento onCerrar={() => setDialogo(null)} onHecho={hecho} />}
    </>
  );
}
