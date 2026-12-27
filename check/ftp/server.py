import sys
from pyftpdlib.authorizers import DummyAuthorizer
from pyftpdlib.handlers import FTPHandler
from pyftpdlib.servers import FTPServer
a=DummyAuthorizer(); a.add_user('tester','Made-Up-1',sys.argv[1],perm='elradfmwMT')
class H(FTPHandler): authorizer=a; timeout=int(sys.argv[2])
FTPServer(('127.0.0.1',2121),H).serve_forever()
