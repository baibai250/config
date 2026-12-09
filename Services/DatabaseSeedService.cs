using JZNB.AOI.InitDB.Models;
using MySqlConnector;
using System;
using System.Collections.Generic;

namespace JZNB.AOI.InitDB.Services
{
    /// <summary>
    /// 与原版 InitDBService 完全一致的非破坏式默认初始数据填充服务（仅当表为空时写入，绝不覆盖旧机台数据）
    /// </summary>
    internal static class DatabaseSeedService
    {
        private const string ZeroPos3D = "{\"X\":0.0,\"Y\":0.0,\"Z\":0.0}";
        private const string IdentityHomMat2D = "[1.0,0.0,0.0,0.0,1.0,0.0]";

        public static void SeedBaseTables(MySqlConnection conn, string dbName, List<TableInitResult> results)
        {
            // 1. CommonConfigInfo
            SeedIfEmpty(conn, dbName, "commonconfiginfo", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `commonconfiginfo`
                      (`MapFormat`,`EnableAutoUpdateLotNo`,`EnableMotionHome`,`RecipeRootPath`,`ProdDataPath`,`TestDataPath`,`DeviceName`,`Customer`,`MICSensorAddress`,`CHRSensorAddress`,`WLISensorAddress`,`RLISensorAddress`)
                      VALUES (1, 1, 1, 'D:\\AB1Config', 'D:\\ProdData', 'D:\\Test', @dev, 'Default', '192.168.137.10', '192.168.170.2', '192.168.1.49', '192.168.1.49');",
                    ("@dev", CommonConfigInfo.DefaultDeviceName));
                return "写入默认 CommonConfigInfo (1 条)";
            });

            // 2. RoleInfo
            SeedIfEmpty(conn, dbName, "roleinfo", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `roleinfo` (`RoleName`,`EnableRecipe`,`EnableHistory`,`EnableManual`,`EnableConfig`,`EnableLog`,`EnableTool`,`IsDeleted`) VALUES
                      ('admin',    1, 1, 1, 1, 0, 0, 0),
                      ('Engineer', 1, 1, 1, 1, 0, 0, 0),
                      ('Operator', 0, 0, 1, 0, 0, 0, 0);");
                return "写入默认角色 (admin / Engineer / Operator)";
            });

            // 3. UserInfo
            SeedIfEmpty(conn, dbName, "userinfo", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `userinfo` (`UserName`,`Password`,`RoleId`,`IsDeleted`) VALUES
                      ('admin',    '123', 1, 0),
                      ('Engineer', '123', 2, 0),
                      ('Operator', '123', 3, 0);");
                return "写入默认账号 (admin / Engineer / Operator)";
            });

            // 4. EFEMConfigInfo
            SeedIfEmpty(conn, dbName, "efemconfiginfo", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `efemconfiginfo` (`IP`,`Port`,`InitTimeout`,`OpenCloseTimeout`,`MoveTimeout`,`NoMoveTimeout`,`Brand`)
                      VALUES ('192.168.0.50', 13001, 120000, 60000, 30000, 10000, 'FCD');");
                return "写入默认 EFEM 配置 (1 条)";
            });

            // 5. LightInfo (DBS / RedLight / WhiteLight)
            SeedIfEmpty(conn, dbName, "lightinfo", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `lightinfo` (`LightID`,`ControllerChannelCount`,`Enable`,`CameraType`,`LightBrand`,`Communicate`,`TcpIpAddress`,`TcpPort`,`MaxIntensity`,`MinIntensity`,`SerialPort`,`ChannelNum`,`SlaveId`,`SerialPortBaudRate`,`SerialPortDataBits`,`SerialPortParity`,`SerialPortStopBits`) VALUES
                      (3, 8, 1, 5, 2, 0, '192.168.1.101', 8080,  255, 0, 3, 1, 1, 9600, 8, 0, 1),
                      (1, 8, 1, 1, 1, 0, '192.168.0.7',   10000, 255, 0, 3, 1, 1, 9600, 8, 0, 1),
                      (2, 8, 1, 0, 0, 0, '192.168.0.2',   40001, 255, 0, 3, 2, 2, 9600, 8, 0, 1);");
                return "写入默认光源配置 (DBS / 红光 / 白光 共 3 条)";
            });

            // 6. AxisInfo (7 轴)
            SeedIfEmpty(conn, dbName, "axisinfo", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `axisinfo` (`AxisName`,`AxisNumber`,`HomeBufferIndex`,`PositiveSoftLimit`,`NegativeSoftLimit`) VALUES
                      ('Stage_X',  1, 1, 466, -50),
                      ('Stage_Y',  0, 0, 463, -55),
                      ('Stage_Y2', 2, 0, 0,   0),
                      ('Stage_Z',  4, 2, 28,  -42),
                      ('Stage_R',  5, 3, 0,   0),
                      ('TTV_X',    6, 8, 330, -0.01),
                      ('TTV_R',    7, 9, 0,   0);");
                return "写入默认轴参数 (7 轴)";
            });

            // 7. MotionParam (HIGH 6 条 + LOW 6 条)
            SeedIfEmpty(conn, dbName, "motionparam", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `motionparam` (`Type`,`AxisName`,`Velocity`,`Acceleration`,`Deceleration`,`KillDeceleration`,`Jerk`) VALUES
                      ('HIGH', 'Stage_X', 500, 5000, 5000, 10000, 50000),
                      ('HIGH', 'Stage_Y', 500, 5000, 5000, 10000, 50000),
                      ('HIGH', 'Stage_Z', 50,  500,  500,  1000,  5000),
                      ('HIGH', 'Stage_R', 20,  200,  200,  400,   2000),
                      ('HIGH', 'TTV_X',   50,  500,  500,  1000,  5000),
                      ('HIGH', 'TTV_R',   20,  200,  200,  400,   2000),
                      ('LOW',  'Stage_X', 100, 1000, 1000, 2000,  10000),
                      ('LOW',  'Stage_Y', 100, 1000, 1000, 2000,  10000),
                      ('LOW',  'Stage_Z', 30,  300,  300,  600,   3000),
                      ('LOW',  'Stage_R', 10,  100,  100,  200,   1000),
                      ('LOW',  'TTV_X',   50,  500,  500,  1000,  5000),
                      ('LOW',  'TTV_R',   20,  200,  200,  400,   2000);");
                return "写入默认运动参数 (HIGH/LOW 共 12 条)";
            });

            // 8. BopixelCameraConfig (2 条)
            SeedIfEmpty(conn, dbName, "bopixelcameraconfig", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `bopixelcameraconfig` (`Name`,`DisplayName`,`CameraType`,`ConnectionType`,`TransportLayerType`,`CardIndex`,`CameraIndex`,`IsAvailable`,`BufferCount`,`PixelFmat`,`ExposureTime`,`Gain`,`IsXFlip`,`IsYFlip`,`FrameRate`,`TriggerMode`,`TriggerSource`,`LineInverter`,`DeviceFramePeriod`,`DeviceExposureTime`,`DevicePulseNumber`) VALUES
                      ('RedLightCamera',   '红光相机', 1, 1, 'CXP', 0, 0, 1, 32, 17825797, 1000, 0, 1, 1, 100, 0, 0, 1, 10000, 1000, 1),
                      ('WhiteLightCamera', '白光相机', 0, 1, 'CXP', 0, 1, 1, 32, 17825797, 1000, 0, 1, 1, 100, 0, 0, 1, 10000, 1000, 1);");
                return "写入默认 Bopixel 相机 (红光 / 白光 共 2 条)";
            });

            // 9. HKCameraConfig (3 条)
            SeedIfEmpty(conn, dbName, "hkcameraconfig", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `hkcameraconfig` (`Name`,`DisplayName`,`CameraType`,`ConnectionType`,`CameraIndex`,`IsAvailable`,`PixelFmat`,`ExposureTime`,`Gain`,`IsXFlip`,`IsYFlip`,`FrameRate`,`TriggerMode`,`TriggerSource`,`LineInverter`,`DeviceFramePeriod`,`DeviceExposureTime`,`DevicePulseNumber`) VALUES
                      ('HK1Camera', '海康相机1', 2, 0, 2, 1, 17825797, 1000, 0, 1, 1, 100, 0, 0, 1, 10000, 1000, 1),
                      ('HK2Camera', '海康相机2', 3, 0, 3, 1, 17825797, 1000, 0, 1, 1, 100, 0, 0, 1, 10000, 1000, 1),
                      ('HK3Camera', '海康相机3', 4, 0, 3, 1, 17825797, 1000, 0, 1, 1, 100, 0, 0, 1, 10000, 1000, 1);");
                return "写入默认海康相机 (HK1 / HK2 / HK3 共 3 条)";
            });

            // 10. DahengCameraConfig (2 条)
            SeedIfEmpty(conn, dbName, "dahengcameraconfig", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `dahengcameraconfig` (`Name`,`DisplayName`,`CameraType`,`ConnectionType`,`CameraIndex`,`IsAvailable`,`PixelFmat`,`ExposureTime`,`Gain`,`IsXFlip`,`IsYFlip`,`FrameRate`,`TriggerMode`,`TriggerSource`,`LineInverter`,`DeviceFramePeriod`,`DeviceExposureTime`,`DevicePulseNumber`) VALUES
                      ('DahengCamera1', '大恒相机1', 6, 0, 6, 1, 17825797, 1000, 0, 1, 1, 100, 0, 0, 1, 10000, 1000, 1),
                      ('DahengCamera2', '大恒相机2', 7, 0, 7, 1, 17825797, 1000, 0, 1, 1, 100, 0, 0, 1, 10000, 1000, 1);");
                return "写入默认大恒相机 (Daheng1 / Daheng2 共 2 条)";
            });

            // 11. ToupCameraConfig (1 条)
            SeedIfEmpty(conn, dbName, "toupcameraconfig", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `toupcameraconfig` (`Name`,`DisplayName`,`CameraType`,`ConnectionType`,`CameraIndex`,`IsAvailable`,`PixelFmat`,`ExposureTime`,`Gain`,`IsXFlip`,`IsYFlip`,`FrameRate`,`TriggerMode`,`TriggerSource`,`LineInverter`,`DeviceFramePeriod`,`DeviceExposureTime`,`DevicePulseNumber`) VALUES
                      ('ToupCamera', '图谱相机', 8, 0, 6, 1, 17825797, 1000, 0, 1, 1, 100, 0, 0, 1, 10000, 1000, 1);");
                return "写入默认图谱相机 (1 条)";
            });

            // 12. RotationCenterCaliResult (1 条)
            SeedIfEmpty(conn, dbName, "rotationcentercaliresult", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `rotationcentercaliresult` (`CameraType`,`Magnification`,`CameraKey`,`LensKey`,`CenterX`,`CenterY`)
                      VALUES (0, 2, 'WhiteLightCamera', '白光2X镜头', 227.74213027159277, 108.11926862054817);");
                return "写入默认旋转中心标定记录 (1 条)";
            });

            // 13. TurretConfig + PixelSizeCaliResult + LensConfig (联动初始化)
            SeedIfEmpty(conn, dbName, "turretconfig", results, () =>
            {
                var redTurretId = ExecInsertReturnId(conn,
                    @"INSERT INTO `turretconfig` (`CameraType`,`Name`,`Enable`,`LensCount`,`CurrentLensIndex`,`TurretBrand`,`Protocol`,`TcpIpAddress`,`TcpPort`,`SerialPort`,`SerialPortBaudRate`,`SerialPortDataBits`,`SerialPortParity`,`SerialPortStopBits`,`SerialPortHandshake`,`VelocitySet`,`PulseLength`,`SwitchTimeout`,`StabilizationDelay`)
                      VALUES (1, '红光相机转塔', 1, 3, 5, 0, 1, '192.168.1.100', 5000, 80, 115200, 8, 2, 1, 2, 600, 384, 5000, 200);");

                var whiteTurretId = ExecInsertReturnId(conn,
                    @"INSERT INTO `turretconfig` (`CameraType`,`Name`,`Enable`,`LensCount`,`CurrentLensIndex`,`TurretBrand`,`Protocol`,`TcpIpAddress`,`TcpPort`,`SerialPort`,`SerialPortBaudRate`,`SerialPortDataBits`,`SerialPortParity`,`SerialPortStopBits`,`SerialPortHandshake`,`VelocitySet`,`PulseLength`,`SwitchTimeout`,`StabilizationDelay`)
                      VALUES (0, '白光相机转塔', 1, 3, 2, 0, 1, '192.168.1.101', 5001, 7, 115200, 8, 2, 1, 2, 600, 384, 5000, 200);");

                if (CountRows(conn, "lensconfig") == 0)
                {
                    var lenses = new (long TurretId, string Name, int Mag, long Pos)[]
                    {
                        (redTurretId,   "红光5X镜头",  5,  -13950),
                        (redTurretId,   "红光10X镜头", 10, -404000),
                        (whiteTurretId, "白光2X镜头",  2,  -400000),
                        (whiteTurretId, "白光10X镜头", 10, -10000)
                    };
                    foreach (var l in lenses)
                    {
                        var caliId = ExecInsertReturnId(conn,
                            @"INSERT INTO `pixelsizecaliresult` (`Success`,`PixelSizeX`,`PixelSizeY`,`RotationDeg`,`RmsError`,`MaxError`,`HomMat2D`,`PointCount`)
                              VALUES (0, 0, 0, 0, 0, 0, @mat, 0);",
                            ("@mat", IdentityHomMat2D));

                        Exec(conn,
                            @"INSERT INTO `lensconfig` (`TurretId`,`PixelSizeCaliID`,`Name`,`Enable`,`Magnification`,`Pos`,`IsReference`,`OffsetX`,`OffsetY`,`OffsetZ`,`OffsetAngle`,`RotationCenterCaliID`)
                              VALUES (@tid, @cid, @name, 1, @mag, @pos, 0, 0, 0, 0, 0, 0);",
                            ("@tid", l.TurretId), ("@cid", caliId), ("@name", l.Name), ("@mag", l.Mag), ("@pos", l.Pos));
                    }
                }
                return "写入默认转塔(2) + 镜头(4) + 像素标定(4)";
            });

            // 14. SystemCaliData + CameraCalibration + MeasureHeight/Thickness + LensCalibration
            long sysCaliId = 0;
            SeedIfEmpty(conn, dbName, "systemcalidata", results, () =>
            {
                sysCaliId = ExecInsertReturnId(conn,
                    @"INSERT INTO `systemcalidata` (`MarkPointReference`,`IsValid`) VALUES (@pos, 0);",
                    ("@pos", ZeroPos3D));
                return "写入默认系统标定主记录 (1 条)";
            });
            if (sysCaliId <= 0)
                sysCaliId = QueryFirstId(conn, "systemcalidata", "SystemCaliDataId");

            if (sysCaliId > 0)
            {
                SeedIfEmpty(conn, dbName, "cameracalibration", results, () =>
                {
                    var cams = new (int Type, string Name)[]
                    {
                        (0, "WhiteLightCamera"), (1, "RedLightCamera"),
                        (2, "HK1"), (3, "HK2"), (4, "HK3"),
                        (6, "Daheng1"), (7, "Daheng2"), (8, "ToupCam")
                    };
                    foreach (var c in cams)
                    {
                        Exec(conn,
                            @"INSERT INTO `cameracalibration` (`SystemCaliDataId`,`CameraType`,`CameraName`) VALUES (@sid, @type, @name);",
                            ("@sid", sysCaliId), ("@type", c.Type), ("@name", c.Name));
                    }
                    return "写入默认相机标定记录 (8 条)";
                });

                SeedIfEmpty(conn, dbName, "measureheightcalibration", results, () =>
                {
                    Exec(conn,
                        @"INSERT INTO `measureheightcalibration` (`SystemCaliDataId`,`BaseValue`,`MarkPosition`,`IsCalibrated`) VALUES (@sid, 0, @pos, 0);",
                        ("@sid", sysCaliId), ("@pos", ZeroPos3D));
                    return "写入默认测高标定记录 (1 条)";
                });

                SeedIfEmpty(conn, dbName, "measurethicknesscalibration", results, () =>
                {
                    Exec(conn,
                        @"INSERT INTO `measurethicknesscalibration` (`SystemCaliDataId`,`MarkPosition`,`IsCalibrated`,`CHRMarkPosition`,`ChrIsCalibrated`,`WliMarkPosition`,`WliIsCalibrated`,`RliMarkPosition`,`RliIsCalibrated`)
                          VALUES (@sid, @pos, 0, @pos, 0, @pos, 0, @pos, 0);",
                        ("@sid", sysCaliId), ("@pos", ZeroPos3D));
                    return "写入默认测厚标定记录 (1 条)";
                });

                SeedIfEmpty(conn, dbName, "lenscalibration", results, () =>
                {
                    var camIdMap = QueryCameraCaliIds(conn);
                    var lensSeeds = new (int CamType, int LensMag)[]
                    {
                        (0, 2), (0, 10),
                        (1, 5), (1, 10),
                        (2, 1), (3, 1), (4, 1),
                        (6, 2), (6, 10),
                        (7, 5), (7, 10),
                        (8, 5)
                    };
                    int inserted = 0;
                    foreach (var item in lensSeeds)
                    {
                        if (!camIdMap.TryGetValue(item.CamType, out var camCaliId)) continue;
                        Exec(conn,
                            @"INSERT INTO `lenscalibration` (`CameraCaliId`,`LensType`,`CameraType`,`MarkPosition`,`IsCalibrated`)
                              VALUES (@cid, @mag, @ctype, @pos, 0);",
                            ("@cid", camCaliId), ("@mag", item.LensMag), ("@ctype", item.CamType), ("@pos", ZeroPos3D));
                        inserted++;
                    }
                    return $"写入默认镜头标定记录 ({inserted} 条)";
                });
            }

            // 15. TowerConfigInfo (6 种状态)
            SeedIfEmpty(conn, dbName, "towerconfiginfo", results, () =>
            {
                Exec(conn,
                    @"INSERT INTO `towerconfiginfo` (`TowerState`,`RedLedState`,`GreenLedState`,`YellowLedState`,`BlueLedState`,`BuzzerState`) VALUES
                      ('IDLE',    'OFF', 'OFF',  'OFF',  'OFF',   'OFF'),
                      ('RUN',     'OFF', 'KEEP', 'KEEP', 'BLINK', 'OFF'),
                      ('SUCCEED', 'OFF', 'ON',   'KEEP', 'KEEP',  'OFF'),
                      ('FOUPON',  'OFF', 'KEEP', 'ON',   'KEEP',  'OFF'),
                      ('FOUPOFF', 'OFF', 'KEEP', 'OFF',  'KEEP',  'OFF'),
                      ('ALARM',   'ON',  'KEEP', 'KEEP', 'KEEP',  'ON');");
                return "写入默认三色灯配置 (6 种状态)";
            });

            // 16. EAPConfigInfo (1 条)
            SeedIfEmpty(conn, dbName, "eapconfiginfo", results, () =>
            {
                Exec(conn, @"INSERT INTO `eapconfiginfo` (`LocalIP`,`LocalPort`,`DeviceID`) VALUES ('127.0.0.1', 5000, 1);");
                return "写入默认 EAP 配置 (1 条)";
            });

            // 17. OneKeyCalibrationData (1 条)
            SeedIfEmpty(conn, dbName, "onekeycalibrationdata", results, () =>
            {
                Exec(conn, @"INSERT INTO `onekeycalibrationdata` (`HeightPosDataJson`,`ThicknessPosDataJson`) VALUES ('[]', '[]');");
                return "写入默认一键标定数据 (1 条)";
            });
        }

        public static void SeedJobTables(MySqlConnection conn, string dbName, List<TableInitResult> results)
        {
            // 1. VariableInfo (19 条 SECS/GEM 变量)
            SeedIfEmpty(conn, dbName, "variableinfo", results, () =>
            {
                var vars = new (int Id, string Name, string Type, string Format)[]
                {
                    (1001, "MachineState",             "SV", "U1"),
                    (1002, "EquipmentModel",           "EC", "ASCII"),
                    (1003, "ControlState",             "SV", "U1"),
                    (1004, "CurrentControlJob",        "DV", "ASCII"),
                    (1005, "CurrentProcessJob",        "DV", "ASCII"),
                    (1006, "CurrentControlJobState",   "DV", "U1"),
                    (1007, "CurrentProcessJobState",   "DV", "U1"),
                    (1008, "CurrentRecipe",            "DV", "ASCII"),
                    (1009, "CurrentLot",               "DV", "ASCII"),
                    (1010, "CurrentLoadPortNum",       "DV", "U1"),
                    (1011, "CurrentCarrierID",         "DV", "ASCII"),
                    (1012, "SlotMap",                  "DV", "ASCII"),
                    (1013, "AccessMode",               "DV", "U1"),
                    (1014, "CurrentSubstrateID",       "DV", "ASCII"),
                    (1015, "CurrentSubstrateLocation", "DV", "ASCII"),
                    (1016, "Rows",                     "DV", "U4"),
                    (1017, "Columns",                  "DV", "U4"),
                    (1018, "CurrentRow",               "DV", "U4"),
                    (1019, "CurrentColumn",            "DV", "U4")
                };

                foreach (var v in vars)
                {
                    Exec(conn,
                        @"INSERT INTO `variableinfo` (`VarID`,`Type`,`Name`,`Description`,`Value`,`ValueFormat`,`MinValue`,`MaxValue`,`DefValue`,`Unit`)
                          VALUES (@id, @type, @name, '', '', @fmt, '', '', '', '');",
                        ("@id", v.Id), ("@type", v.Type), ("@name", v.Name), ("@fmt", v.Format));
                }
                return $"写入默认 SECS/GEM 变量 ({vars.Length} 条)";
            });

            // 2. EventInfo (26 条 SECS/GEM 事件)
            SeedIfEmpty(conn, dbName, "eventinfo", results, () =>
            {
                var events = new (int Ceid, string Name)[]
                {
                    (2001, "MachineStateChanged"),
                    (2002, "ControlStateChanged"),
                    (2003, "ControlJobStateChanged"),
                    (2004, "ProcessJobStateChanged"),
                    (2005, "MaterialArrived"),
                    (2006, "MaterialRemoved"),
                    (2007, "ReadyToLoad"),
                    (2008, "ReadyToUnload"),
                    (2009, "CarrierIDAvailable"),
                    (2010, "CarrierIDReadFailed"),
                    (2011, "CarrierClamped"),
                    (2012, "CarrierUnclamped"),
                    (2013, "CarrierDocked"),
                    (2014, "CarrierUndocked"),
                    (2015, "CarrierDoorOpened"),
                    (2016, "CarrierDoorClosed"),
                    (2017, "CarrierMapAvailable"),
                    (2018, "CarrierMapFailed"),
                    (2019, "AccessModeChanged"),
                    (2021, "Occupied"),
                    (2022, "Unoccupied"),
                    (2023, "WaferProcessStart"),
                    (2024, "WaferProcessEnd"),
                    (2025, "SlotmapVerifySuccess"),
                    (2026, "SlotmapVerifyFailed"),
                    (2027, "InitCompleted")
                };

                foreach (var ev in events)
                {
                    Exec(conn,
                        @"INSERT INTO `eventinfo` (`CEID`,`Name`,`Description`,`Enable`)
                          VALUES (@ceid, @name, '', 1);",
                        ("@ceid", ev.Ceid), ("@name", ev.Name));
                }
                return $"写入默认 SECS/GEM 事件 ({events.Length} 条)";
            });
        }

        private static void SeedIfEmpty(MySqlConnection conn, string dbName, string tableName, List<TableInitResult> results, Func<string> seedAction)
        {
            try
            {
                if (CountRows(conn, tableName) > 0)
                    return;

                var msg = seedAction();
                results.Add(new TableInitResult
                {
                    Database = dbName,
                    TableName = tableName,
                    Action = "写入初始数据",
                    Success = true,
                    Message = msg
                });
            }
            catch (Exception ex)
            {
                results.Add(new TableInitResult
                {
                    Database = dbName,
                    TableName = tableName,
                    Action = "写入初始数据失败",
                    Success = false,
                    Message = ex.Message
                });
            }
        }

        private static long CountRows(MySqlConnection conn, string tableName)
        {
            using var cmd = new MySqlCommand($"SELECT COUNT(*) FROM `{tableName}`;", conn);
            return Convert.ToInt64(cmd.ExecuteScalar());
        }

        private static long QueryFirstId(MySqlConnection conn, string tableName, string pkColumn)
        {
            using var cmd = new MySqlCommand($"SELECT `{pkColumn}` FROM `{tableName}` LIMIT 1;", conn);
            var val = cmd.ExecuteScalar();
            return val == null || val == DBNull.Value ? 0 : Convert.ToInt64(val);
        }

        private static Dictionary<int, long> QueryCameraCaliIds(MySqlConnection conn)
        {
            var map = new Dictionary<int, long>();
            using var cmd = new MySqlCommand("SELECT `CameraType`, `CameraCaliId` FROM `cameracalibration`;", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var type = reader.GetInt32(0);
                var id = reader.GetInt64(1);
                map[type] = id;
            }
            return map;
        }

        private static void Exec(MySqlConnection conn, string sql, params (string Name, object Value)[] parameters)
        {
            using var cmd = new MySqlCommand(sql, conn);
            foreach (var p in parameters)
                cmd.Parameters.AddWithValue(p.Name, p.Value);
            cmd.ExecuteNonQuery();
        }

        private static long ExecInsertReturnId(MySqlConnection conn, string sql, params (string Name, object Value)[] parameters)
        {
            using var cmd = new MySqlCommand(sql + " SELECT LAST_INSERT_ID();", conn);
            foreach (var p in parameters)
                cmd.Parameters.AddWithValue(p.Name, p.Value);
            return Convert.ToInt64(cmd.ExecuteScalar());
        }
    }
}
