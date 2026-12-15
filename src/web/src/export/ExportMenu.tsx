import {
  makeStyles,
  Menu,
  MenuButton,
  MenuGroup,
  MenuGroupHeader,
  MenuItem,
  MenuList,
  MenuPopover,
  MenuTrigger,
  Spinner,
  Tooltip,
} from '@fluentui/react-components';
import {
  ArrowExportRegular,
  CodeRegular,
  DocumentRegular,
  ImageRegular,
  MapRegular,
  TextBulletListTreeRegular,
} from '@fluentui/react-icons';
import { useState } from 'react';
import { useBackend } from '../api/backend';
import { ApiError } from '../api/httpApi';
import { fileNameOf, save } from '../common/download';
import type { ExportedFile, ExportFormat } from '../map/types';
import { useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import type { ImageFormat } from './mapImage';

const useStyles = makeStyles({
  // Only the icon when the bar is narrow, as small as the other buttons there.
  button: {
    '@media (max-width: 700px)': { minWidth: 'auto' },
  },
  text: {
    '@media (max-width: 700px)': { display: 'none' },
  },
});

/** "Export" in the top bar: a report, an image or a file for other tools. Viewers can use it too. */
export function ExportMenu() {
  const styles = useStyles();
  const { info, actions } = useRoom();
  const { api } = useBackend();
  const takePicture = useUi((ui) => ui.takePicture);
  const [isBusy, setIsBusy] = useState(false);

  async function download(make: () => Promise<ExportedFile>) {
    setIsBusy(true);
    try {
      const file = await make();
      save(file.content, file.fileName);
    } catch (error) {
      actions.notify(
        error instanceof ApiError && error.status < 500 ? error.message : strings.exports.failed,
      );
    } finally {
      setIsBusy(false);
    }
  }

  const fromServer = (format: ExportFormat) => () =>
    void download(() => api.exportMap(info.id, format));

  const image = (format: ImageFormat) => () =>
    void download(async () => {
      if (!takePicture) {
        throw new Error('The map is not on the screen.');
      }
      return {
        content: await takePicture(format),
        fileName: fileNameOf(info.title, new Date(), format),
      };
    });

  // The report shows the same picture as the screen, so the browser makes it.
  const report = () =>
    void download(async () => {
      let picture: Blob | undefined;
      try {
        picture = takePicture ? await takePicture('png') : undefined;
      } catch {
        actions.notify(strings.exports.imageFailed);
      }
      return api.exportMap(info.id, 'word', picture);
    });

  return (
    <Menu>
      <MenuTrigger disableButtonEnhancement>
        <Tooltip
          content={isBusy ? strings.exports.busy : strings.exports.hint}
          relationship="description"
        >
          <MenuButton
            appearance="subtle"
            className={styles.button}
            menuIcon={{ className: styles.text }}
            aria-label={strings.exports.menu}
            icon={isBusy ? <Spinner size="extra-tiny" /> : <ArrowExportRegular />}
            disabledFocusable={isBusy}
          >
            <span className={styles.text}>{strings.exports.menu}</span>
          </MenuButton>
        </Tooltip>
      </MenuTrigger>
      <MenuPopover>
        <MenuList>
          <MenuGroup>
            <MenuGroupHeader>{strings.exports.report}</MenuGroupHeader>
            <MenuItem icon={<DocumentRegular />} onClick={report}>
              {strings.exports.word}
            </MenuItem>
            <MenuItem icon={<CodeRegular />} onClick={fromServer('markdown')}>
              {strings.exports.markdown}
            </MenuItem>
          </MenuGroup>
          <MenuGroup>
            <MenuGroupHeader>{strings.exports.image}</MenuGroupHeader>
            <MenuItem icon={<ImageRegular />} onClick={image('png')} disabled={!takePicture}>
              {strings.exports.png}
            </MenuItem>
            <MenuItem icon={<ImageRegular />} onClick={image('svg')} disabled={!takePicture}>
              {strings.exports.svg}
            </MenuItem>
          </MenuGroup>
          <MenuGroup>
            <MenuGroupHeader>{strings.exports.otherTools}</MenuGroupHeader>
            <MenuItem icon={<MapRegular />} onClick={fromServer('json')}>
              {strings.exports.json}
            </MenuItem>
            <MenuItem icon={<TextBulletListTreeRegular />} onClick={fromServer('opml')}>
              {strings.exports.opml}
            </MenuItem>
          </MenuGroup>
        </MenuList>
      </MenuPopover>
    </Menu>
  );
}
