-- phpMyAdmin SQL Dump
-- version 4.7.0
-- https://www.phpmyadmin.net/
--
-- Host: 127.0.0.1
-- Generation Time: Sep 05, 2025 at 11:59 PM
-- Server version: 10.1.26-MariaDB
-- PHP Version: 7.1.8

SET SQL_MODE = "NO_AUTO_VALUE_ON_ZERO";
SET AUTOCOMMIT = 0;
START TRANSACTION;
SET time_zone = "+00:00";


/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!40101 SET NAMES utf8mb4 */;

--
-- Database: `plyometric_db`
--

-- --------------------------------------------------------

--
-- Table structure for table `coaches`
--

CREATE TABLE `coaches` (
  `CoachId` int(11) NOT NULL,
  `FullName` longtext NOT NULL,
  `Username` varchar(95) NOT NULL,
  `PasswordHash` longtext NOT NULL,
  `CreatedUtc` datetime(6) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

--
-- Dumping data for table `coaches`
--

INSERT INTO `coaches` (`CoachId`, `FullName`, `Username`, `PasswordHash`, `CreatedUtc`) VALUES
(1, 'mouad zaouia', 'mouad', '100000.qXT6sYrJnlAYFyL2+hUqmA==.DXWAb9D6osQynq4+0xTcEWIM09qrVpj0d5qM2Z3Uu9Q=', '2025-08-27 13:08:58.118225');

-- --------------------------------------------------------

--
-- Table structure for table `players`
--

CREATE TABLE `players` (
  `PlayerId` int(11) NOT NULL,
  `Username` longtext NOT NULL,
  `FullName` longtext NOT NULL,
  `BirthDate` datetime(6) DEFAULT NULL,
  `Position` longtext NOT NULL,
  `CoachId` int(11) DEFAULT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

--
-- Dumping data for table `players`
--

INSERT INTO `players` (`PlayerId`, `Username`, `FullName`, `BirthDate`, `Position`, `CoachId`) VALUES
(5, 'sofyan', 'sofyan el', '2003-08-01 00:00:00.000000', 'DEF', 1),
(6, 'Ayoub.m', 'Ayoub Elm', '2000-03-03 00:00:00.000000', 'DEF', 1),
(7, 'simo.el', 'simo elabd', '2002-08-08 00:00:00.000000', 'MID', 1),
(8, 'el.hassan', 'hassan el', '2006-03-02 00:00:00.000000', 'MID', 1),
(9, 'hossam.de', 'hossam', '2005-05-01 00:00:00.000000', 'DEF', 1),
(10, 'imran.se', 'imran', '2001-02-08 00:00:00.000000', 'MID', 1),
(11, 'yassine.me', 'yassine', '2007-11-17 00:00:00.000000', 'FWD', 1),
(13, 'achraf.maz', 'Achraf', '2005-07-26 00:00:00.000000', 'GKP', 1);

-- --------------------------------------------------------

--
-- Table structure for table `reps`
--

CREATE TABLE `reps` (
  `RepId` int(11) NOT NULL,
  `SessionId` int(11) NOT NULL,
  `Index` int(11) NOT NULL,
  `JumpHeightCm` double DEFAULT NULL,
  `FlightMs` double DEFAULT NULL,
  `GctMs` double DEFAULT NULL,
  `LateralCm` double DEFAULT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

--
-- Dumping data for table `reps`
--

INSERT INTO `reps` (`RepId`, `SessionId`, `Index`, `JumpHeightCm`, `FlightMs`, `GctMs`, `LateralCm`) VALUES
(13, 4, 1, NULL, 266.6666666666667, 466.6666666666668, 40.186419319482255),
(14, 4, 2, NULL, 299.99999999999983, 600.0000000000001, 58.95592930832412),
(15, 4, 3, NULL, 366.66666666666646, 566.6666666666669, 84.953339808829),
(16, 4, 4, NULL, 200.00000000000017, 599.9999999999997, 42.92752609408395),
(17, 4, 5, NULL, 266.66666666666663, 633.3333333333333, 55.65545208024141),
(18, 4, 6, NULL, 200.00000000000017, NULL, 41.21742699683619),
(19, 5, 1, 15.5332510755142, 533.3193717277487, 933.3089005235602, NULL),
(20, 5, 2, 14.290221045064168, 499.9869109947644, 933.3089005235602, NULL),
(21, 5, 3, 14.144143403647822, 499.9869109947644, 933.3089005235602, NULL),
(22, 5, 4, 13.29518709964353, 499.9869109947644, 933.3089005235602, NULL),
(23, 5, 5, 11.068696197225979, 466.6544502617801, 933.3089005235602, NULL),
(24, 5, 6, 15.59875247366251, 533.3193717277487, NULL, NULL),
(34, 8, 1, 32.19729961678583, 600, 1533.3333333333333, NULL),
(35, 8, 2, 25.85224071561985, 533.3333333333334, NULL, NULL),
(36, 8, 3, NULL, NULL, NULL, NULL),
(37, 8, 4, NULL, NULL, NULL, NULL),
(38, 8, 5, NULL, NULL, NULL, NULL),
(39, 8, 6, NULL, NULL, NULL, NULL),
(40, 8, 7, NULL, NULL, NULL, NULL),
(41, 9, 1, 0.7940736254485546, 216.66666666666666, 900, NULL),
(42, 9, 2, 1.4154601744640156, 266.6666666666667, 950, NULL),
(43, 9, 3, 0.5130817551686453, 233.33333333333334, 966.6666666666666, NULL),
(44, 9, 4, 1.2790757319242838, 233.33333333333334, 933.3333333333334, NULL),
(45, 9, 5, 0.30678287696010986, 233.33333333333334, 950, NULL),
(46, 9, 6, 1.9142896424767353, 233.33333333333334, 916.6666666666666, NULL),
(47, 9, 7, 1.306424180881655, 233.33333333333334, 950, NULL),
(48, 9, 8, 0.6532516928939109, 233.33333333333334, 983.3333333333334, NULL),
(49, 9, 9, 0.19763518424771256, 166.66666666666666, 1016.6666666666666, NULL),
(50, 9, 10, 1.7208400342919694, 200, NULL, NULL),
(51, 9, 11, NULL, NULL, NULL, NULL),
(52, 10, 1, NULL, 233.33333333333334, 466.6666666666668, 35.81942155764343),
(53, 10, 2, NULL, 333.33333333333326, 566.6666666666666, 66.81381931681479),
(54, 10, 3, NULL, 366.66666666666646, 566.6666666666669, 84.953339808829),
(55, 10, 4, NULL, 200.00000000000017, 633.3333333333333, 42.92752609408395),
(56, 10, 5, NULL, 266.66666666666663, 633.3333333333328, 57.12770909705686),
(57, 10, 6, NULL, 166.66666666666697, 1599.9999999999995, 35.205709184316454),
(58, 10, 7, NULL, 133.33333333333374, 766.6666666666666, 29.511799407587898),
(59, 10, 8, NULL, 200.00000000000017, NULL, 46.39470038315037),
(60, 11, 1, 0, 399.9895287958115, 1099.9712041884816, NULL),
(61, 11, 2, 2.712700299161312, 366.6570680628272, 1066.6387434554974, NULL),
(62, 11, 3, 0.8577727005973189, 333.32460732984293, 1099.9712041884816, NULL),
(63, 11, 4, 1.4136432757433137, 366.6570680628272, 1033.306282722513, NULL),
(64, 11, 5, 1.169656456874313, 366.6570680628272, 1066.6387434554974, NULL),
(65, 11, 6, 0, 366.6570680628272, 1099.9712041884816, NULL),
(66, 11, 7, 1.438938881882959, 366.6570680628272, 1099.9712041884816, NULL),
(67, 11, 8, 2.6624850797130812, 366.6570680628272, NULL, NULL),
(68, 11, 9, NULL, NULL, NULL, NULL),
(69, 12, 1, NULL, 233.33333333333334, 466.6666666666668, 35.81942155764343),
(70, 12, 2, NULL, 333.33333333333326, 566.6666666666666, 66.81381931681479),
(71, 12, 3, NULL, 366.66666666666646, 566.6666666666669, 84.953339808829),
(72, 12, 4, NULL, 200.00000000000017, 633.3333333333333, 42.92752609408395),
(73, 12, 5, NULL, 266.66666666666663, 633.3333333333328, 57.12770909705686),
(74, 12, 6, NULL, 166.66666666666697, 1599.9999999999995, 35.205709184316454),
(75, 12, 7, NULL, 133.33333333333374, 766.6666666666666, 29.511799407587898),
(76, 12, 8, NULL, 200.00000000000017, NULL, 46.39470038315037),
(77, 13, 1, NULL, 300.00000000000006, 433.33333333333337, 21.407753401089273),
(78, 13, 2, NULL, 266.66666666666663, 533.3333333333333, 31.517646006662982),
(79, 13, 3, NULL, 200.00000000000017, 466.6666666666668, 5.018816410963948),
(80, 13, 4, NULL, 166.66666666666652, 633.3333333333333, 8.14201023011469),
(81, 13, 5, NULL, 100.00000000000009, 566.6666666666669, 5.428266870640686),
(82, 13, 6, NULL, 166.66666666666606, 566.6666666666673, 7.99748324081038),
(83, 13, 7, NULL, 199.9999999999993, 566.6666666666673, 14.854316713482016),
(84, 13, 8, NULL, 66.66666666666731, 599.9999999999997, 1.0661277169194752),
(85, 13, 9, NULL, 166.66666666666697, 1333.333333333333, 12.543672411558727),
(86, 13, 10, NULL, 166.66666666666606, 566.6666666666682, 7.157613704698379);

-- --------------------------------------------------------

--
-- Table structure for table `sessions`
--

CREATE TABLE `sessions` (
  `SessionId` int(11) NOT NULL,
  `PlayerId` int(11) NOT NULL,
  `CoachId` int(11) DEFAULT NULL,
  `ExerciseName` varchar(40) NOT NULL,
  `StartedAtUtc` datetime(6) NOT NULL,
  `EndedAtUtc` datetime(6) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

--
-- Dumping data for table `sessions`
--

INSERT INTO `sessions` (`SessionId`, `PlayerId`, `CoachId`, `ExerciseName`, `StartedAtUtc`, `EndedAtUtc`) VALUES
(1, 5, 1, 'Lateral Bounds', '2025-08-28 11:21:28.939211', '2025-08-28 11:23:45.841639'),
(2, 5, 1, 'Lateral Bounds', '2025-08-28 11:30:34.781119', '2025-08-28 11:31:42.367963'),
(3, 5, 1, 'Lateral Bounds', '2025-08-28 12:45:21.857703', '2025-08-28 12:47:20.382616'),
(4, 5, 1, 'Lateral Bounds', '2025-08-28 13:11:17.038630', '2025-08-28 13:12:56.507793'),
(5, 6, 1, 'Squat & Jump', '2025-08-28 14:31:48.428724', '2025-08-28 14:33:18.760112'),
(8, 13, 1, 'Squat & Jump', '2025-08-28 20:56:40.579913', '2025-08-28 20:59:08.569461'),
(9, 13, 1, 'Squat & Jump', '2025-08-29 10:22:24.390494', '2025-08-29 10:25:28.712251'),
(10, 5, 1, 'Lateral Bounds', '2025-08-29 15:37:31.242382', '2025-08-29 15:41:46.065703'),
(11, 6, 1, 'Squat & Jump', '2025-08-29 15:50:11.524986', '2025-08-29 15:51:57.975247'),
(12, 8, 1, 'Lateral Bounds', '2025-09-03 21:17:16.631623', '2025-09-03 21:19:11.099357'),
(13, 8, 1, 'Lateral Bounds', '2025-09-04 19:41:14.644078', '2025-09-04 19:43:10.314226');

-- --------------------------------------------------------

--
-- Table structure for table `sessionsummaries`
--

CREATE TABLE `sessionsummaries` (
  `SessionSummaryId` int(11) NOT NULL,
  `SessionId` int(11) NOT NULL,
  `TotalReps` int(11) NOT NULL,
  `AvgFlightMs` double NOT NULL,
  `AvgGctMs` double NOT NULL,
  `AvgJumpHeightCm` double DEFAULT NULL,
  `AvgLateralCm` double DEFAULT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

--
-- Dumping data for table `sessionsummaries`
--

INSERT INTO `sessionsummaries` (`SessionSummaryId`, `SessionId`, `TotalReps`, `AvgFlightMs`, `AvgGctMs`, `AvgJumpHeightCm`, `AvgLateralCm`) VALUES
(4, 4, 6, 266.6666666666667, 573.3333333333334, NULL, 53.98268226796616),
(5, 5, 6, 505.5423211169284, 933.30890052356, 13.988375215793035, NULL),
(8, 8, 7, 3166.6666666666665, 1666.6666666666667, 45.80001662920029, NULL),
(9, 9, 11, 225, 946.6666666666666, 1.0100914898757591, NULL),
(10, 10, 8, 237.5000000000001, 747.6190476190476, NULL, 49.84425310618534),
(11, 11, 9, 366.6570680628272, 1083.3049738219895, 1.2818995867465373, NULL),
(12, 12, 8, 237.5000000000001, 747.6190476190476, NULL, 49.84425310618534),
(13, 13, 10, 179.99999999999994, 626.6666666666669, NULL, 11.513370670694055);

-- --------------------------------------------------------

--
-- Table structure for table `__efmigrationshistory`
--

CREATE TABLE `__efmigrationshistory` (
  `MigrationId` varchar(150) NOT NULL,
  `ProductVersion` varchar(32) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

--
-- Dumping data for table `__efmigrationshistory`
--

INSERT INTO `__efmigrationshistory` (`MigrationId`, `ProductVersion`) VALUES
('20250827130749_Initial-Migration', '9.0.8'),
('20250828130659_UpdateRep', '9.0.8');

--
-- Indexes for dumped tables
--

--
-- Indexes for table `coaches`
--
ALTER TABLE `coaches`
  ADD PRIMARY KEY (`CoachId`),
  ADD UNIQUE KEY `IX_Coaches_Username` (`Username`);

--
-- Indexes for table `players`
--
ALTER TABLE `players`
  ADD PRIMARY KEY (`PlayerId`),
  ADD KEY `IX_Players_CoachId` (`CoachId`);

--
-- Indexes for table `reps`
--
ALTER TABLE `reps`
  ADD PRIMARY KEY (`RepId`),
  ADD KEY `IX_Reps_SessionId` (`SessionId`);

--
-- Indexes for table `sessions`
--
ALTER TABLE `sessions`
  ADD PRIMARY KEY (`SessionId`),
  ADD KEY `IX_Sessions_CoachId` (`CoachId`),
  ADD KEY `IX_Sessions_PlayerId` (`PlayerId`);

--
-- Indexes for table `sessionsummaries`
--
ALTER TABLE `sessionsummaries`
  ADD PRIMARY KEY (`SessionSummaryId`),
  ADD UNIQUE KEY `IX_SessionSummaries_SessionId` (`SessionId`);

--
-- Indexes for table `__efmigrationshistory`
--
ALTER TABLE `__efmigrationshistory`
  ADD PRIMARY KEY (`MigrationId`);

--
-- AUTO_INCREMENT for dumped tables
--

--
-- AUTO_INCREMENT for table `coaches`
--
ALTER TABLE `coaches`
  MODIFY `CoachId` int(11) NOT NULL AUTO_INCREMENT, AUTO_INCREMENT=2;
--
-- AUTO_INCREMENT for table `players`
--
ALTER TABLE `players`
  MODIFY `PlayerId` int(11) NOT NULL AUTO_INCREMENT, AUTO_INCREMENT=14;
--
-- AUTO_INCREMENT for table `reps`
--
ALTER TABLE `reps`
  MODIFY `RepId` int(11) NOT NULL AUTO_INCREMENT, AUTO_INCREMENT=87;
--
-- AUTO_INCREMENT for table `sessions`
--
ALTER TABLE `sessions`
  MODIFY `SessionId` int(11) NOT NULL AUTO_INCREMENT, AUTO_INCREMENT=14;
--
-- AUTO_INCREMENT for table `sessionsummaries`
--
ALTER TABLE `sessionsummaries`
  MODIFY `SessionSummaryId` int(11) NOT NULL AUTO_INCREMENT, AUTO_INCREMENT=14;
--
-- Constraints for dumped tables
--

--
-- Constraints for table `players`
--
ALTER TABLE `players`
  ADD CONSTRAINT `FK_Players_Coaches_CoachId` FOREIGN KEY (`CoachId`) REFERENCES `coaches` (`CoachId`);

--
-- Constraints for table `reps`
--
ALTER TABLE `reps`
  ADD CONSTRAINT `FK_Reps_Sessions_SessionId` FOREIGN KEY (`SessionId`) REFERENCES `sessions` (`SessionId`) ON DELETE CASCADE;

--
-- Constraints for table `sessions`
--
ALTER TABLE `sessions`
  ADD CONSTRAINT `FK_Sessions_Coaches_CoachId` FOREIGN KEY (`CoachId`) REFERENCES `coaches` (`CoachId`),
  ADD CONSTRAINT `FK_Sessions_Players_PlayerId` FOREIGN KEY (`PlayerId`) REFERENCES `players` (`PlayerId`) ON DELETE CASCADE;

--
-- Constraints for table `sessionsummaries`
--
ALTER TABLE `sessionsummaries`
  ADD CONSTRAINT `FK_SessionSummaries_Sessions_SessionId` FOREIGN KEY (`SessionId`) REFERENCES `sessions` (`SessionId`) ON DELETE CASCADE;
COMMIT;

/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
