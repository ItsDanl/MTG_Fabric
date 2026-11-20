package org.jupnp;
/** DEV STAND-IN ONLY: jupnp (UPnP port mapping for Forge's own online play). Not used by our bridge. */
public interface UpnpService {
    void startup();
    void shutdown();
    org.jupnp.registry.Registry getRegistry();
    org.jupnp.controlpoint.ControlPoint getControlPoint();
}
