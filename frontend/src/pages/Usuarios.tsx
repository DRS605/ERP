import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Miembro {
  usuarioId: string;
  email: string;
  nombre: string;
  emailVerificado: boolean;
  rol: string;
  rolNombre: string;
  estado: string;
  esYo: boolean;
}
interface Rol {
  codigo: string;
  nombre: string;
}

export function Usuarios() {
  const toast = useToast();
  const [miembros, setMiembros] = useState<Miembro[] | null>(null);
  const [roles, setRoles] = useState<Rol[]>([]);
  const [error, setError] = useState("");
  const [invitar, setInvitar] = useState(false);
  const [gestionar, setGestionar] = useState<Miembro | null>(null);
  const [inv, setInv] = useState({ email: "", nombre: "", rol: "usuario" });
  const [rolSel, setRolSel] = useState("");

  const cargar = useCallback(() => {
    api.get<Miembro[]>("/usuarios").then(setMiembros).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Rol[]>("/roles").then(setRoles).catch(() => setRoles([]));
  }, []);

  async function enviarInvitacion() {
    await api.post("/usuarios/invitar", { email: inv.email.trim(), nombre: inv.nombre.trim() || null, rol: inv.rol });
    setInvitar(false);
    toast("Invitación enviada.", "ok");
    cargar();
  }
  function abrirGestion(m: Miembro) {
    if (m.esYo) return;
    setRolSel(m.rol);
    setGestionar(m);
  }
  async function cambiarRol() {
    if (!gestionar) return;
    await api.post(`/usuarios/${gestionar.usuarioId}/rol`, { rol: rolSel });
    setGestionar(null);
    toast("Rol actualizado.", "ok");
    cargar();
  }
  async function revocar() {
    if (!gestionar || !window.confirm(`¿Revocar el acceso de ${gestionar.nombre || gestionar.email}?`)) return;
    try {
      await api.post(`/usuarios/${gestionar.usuarioId}/revocar`, {});
      setGestionar(null);
      toast("Acceso revocado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo revocar.", "err");
    }
  }

  const columnas: Columna<Miembro>[] = [
    { clave: "nombre", titulo: "Usuario", render: (m) => (<span><strong>{m.nombre || m.email}</strong>{m.esYo && <span className="pill" style={{ marginLeft: 8 }}>Tú</span>}</span>) },
    { clave: "email", titulo: "Email", render: (m) => <span className="muted">{m.email}</span> },
    { clave: "rol", titulo: "Rol", render: (m) => m.rolNombre },
    { clave: "estado", titulo: "Estado", render: (m) => (m.estado === "Activa" ? <span className="pill ok">Activo</span> : <span className="pill warn">{m.estado}</span>) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Usuarios</h1>
        <button className="btn small" onClick={() => { setInv({ email: "", nombre: "", rol: roles[0]?.codigo ?? "usuario" }); setInvitar(true); }}>+ Invitar usuario</button>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {miembros === null && !error && <p className="muted">Cargando…</p>}

      {miembros && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={miembros} claveFila={(m) => m.usuarioId} onFila={abrirGestion} vacio="Sin usuarios." />
        </div>
      )}

      {invitar && (
        <Modal titulo="Invitar usuario" onGuardar={enviarInvitacion} onCerrar={() => setInvitar(false)} textoGuardar="Enviar invitación">
          <label htmlFor="u_email">Email</label>
          <input id="u_email" type="email" value={inv.email} onChange={(e) => setInv({ ...inv, email: e.target.value })} />
          <label htmlFor="u_nombre">Nombre (opcional)</label>
          <input id="u_nombre" value={inv.nombre} onChange={(e) => setInv({ ...inv, nombre: e.target.value })} />
          <label htmlFor="u_rol">Rol</label>
          <select id="u_rol" value={inv.rol} onChange={(e) => setInv({ ...inv, rol: e.target.value })}>
            {roles.map((r) => (
              <option key={r.codigo} value={r.codigo}>{r.nombre}</option>
            ))}
          </select>
        </Modal>
      )}

      {gestionar && (
        <Modal titulo={gestionar.nombre || gestionar.email} onGuardar={cambiarRol} onCerrar={() => setGestionar(null)} textoGuardar="Guardar rol">
          <label htmlFor="u_rolsel">Rol</label>
          <select id="u_rolsel" value={rolSel} onChange={(e) => setRolSel(e.target.value)}>
            {roles.map((r) => (
              <option key={r.codigo} value={r.codigo}>{r.nombre}</option>
            ))}
          </select>
          <div style={{ marginTop: 16, textAlign: "right" }}>
            <button type="button" className="btn small secondary" onClick={revocar} style={{ color: "var(--neg)" }}>Revocar acceso</button>
          </div>
        </Modal>
      )}
    </div>
  );
}
